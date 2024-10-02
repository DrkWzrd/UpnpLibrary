using System.Net.Http.Headers;
using System.Net.Mime;
using System.Net.NetworkInformation;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using UpnpLibrary.ControlPoints.Actions;
using UpnpLibrary.Uda.Common;
using UpnpLibrary.Uda.Common.Control.Actions;
using UpnpLibrary.Uda.Common.Control.Responses;
using UpnpLibrary.Uda.Common.Control.Responses.Contents;
using UpnpLibrary.Uda.Common.Error;
using UpnpLibrary.Uda.Common.Scp;

namespace UpnpLibrary.ControlPoints;

internal abstract class ServiceControlPointBase : IServiceControlPoint
{
    private bool _isDisposed;

    protected HttpClient Client { get; }
    protected Uri ControlUrl { get; }
    protected Uri? EventUrl { get; }
    protected UpnpType ServiceType { get; }
    protected ProductInfoHeaderValue AppProductInfo { get; }

    public ServiceControlPointDefinition Definition { get; }

    protected ServiceControlPointBase(UpnpService service, ServiceControlPointDefinition definition, string appName, string appVersion)
    {
        AppProductInfo = new ProductInfoHeaderValue(appName, appVersion);
        ServiceType = service.ServiceType;
        Client = new HttpClient();
        Client.DefaultRequestHeaders.Clear();
        Definition = definition;
        ControlUrl = service.ControlUrl;
        var eventing = definition.ServiceStateTable.Any(var => var.SendEvents);
        EventUrl = eventing ? service.EventSubUrl : null;
    }

    public abstract Task<ActionResponse> SendActionRequestAsync(IUdaActionBuilder action, CancellationToken token = default);

    public abstract Task<IUpnpEventSubscription> SubscribeToEventsAsync(NetworkInterface localIpNIC, TimeSpan? timeout = null, IEnumerable<string>? requestedVariables = null, CancellationToken token = default);

    internal abstract Task<TimeSpan?> SendSubscriptionRenewalRequestAsync(HttpUpnpEventSubscription subscription, TimeSpan? requestedTimeout, CancellationToken token = default);

    internal abstract Task<bool> SendUnsubscriptionRequestAsync(HttpUpnpEventSubscription subscription, CancellationToken token = default);

    protected static StringContent BuildContent(UdaAction action)
    {
        var contentBody = action.ActionName.Equals("QueryStateVariable", StringComparison.OrdinalIgnoreCase)
            ? GetSoapEnvelopeBodyQuery(action.InArguments?["varName"] ?? throw new InvalidOperationException("Variable name not found."))
            : GetSoapEnvelopeBody(action);

        var content = $"""
            <?xml version="1.0"?>
            <s:Envelope xmlns:s="http://schemas.xmlsoap.org/sopa/envelope" s:encodingStyle="http://schemas.xmlsoap.org/soap.encoding">
                <s:Body>
                    <u:{action.ActionName} xmlns:u="{action.ServiceType}">
                        {contentBody}
                    </u:{action.ActionName}>
                </s:Body>
            </s:Envelope>
            """;
        return new StringContent(content, Encoding.UTF8, MediaTypeNames.Text.Xml);
    }

    protected static ActionResponseContent GetActionResponseContent(XElement root, string? variableName, bool isHttpError)
    {
        var child = GetBodyChild(root);
        return ParseCore(child, variableName, isHttpError);
    }

    private static string GetSoapEnvelopeBodyQuery(object varName)
    {
        return $"""
            <u:varName>{varName}</u:varName>
            """;
    }

    private static string GetSoapEnvelopeBody(UdaAction action)
    {
        var builder = new StringBuilder(256);
        var settings = new XmlWriterSettings
        {
            ConformanceLevel = ConformanceLevel.Fragment,
            Indent = true,
        };
        using (var writer = XmlWriter.Create(builder, settings))
        {
            if (action.InArguments is not null)
                foreach (var kvp in action.InArguments)
                    writer.WriteElementString(kvp.Key, GetStringValue(kvp.Value));
        }
        return builder.ToString();
    }

    private static string GetStringValue(object obj)
    {
        return obj switch
        {
            ConnectionProtocol cp => cp.ToString().ToUpper(),
            TimeSpan ts => ts.TotalSeconds.ToString("0"),
            bool b => b ? "1" : "0",
            _ => obj.ToString() ?? string.Empty
        };
    }

    private static ActionResponseContent ParseCore(XElement xElement, string? variableName, bool isHttpError)
    {
        if (isHttpError)
            return new ActionResponseContent(ProcessFaultContent(xElement));

        var serviceTypesNamespaces = xElement.Attributes().Where(atr => atr.IsNamespaceDeclaration && Utils.IsValidServiceUrn(atr.Value));
        if (!serviceTypesNamespaces.Any())
            throw new InvalidDataException("No valid serviceType found.");

        var upnpMethod = xElement.Name.LocalName.Replace("Response", "", StringComparison.OrdinalIgnoreCase);
        var serviceType = serviceTypesNamespaces.First().Value ?? throw new InvalidDataException("No valid serviceType found.");

        var outArguments = xElement.Elements().Any() ? xElement.Elements().ToDictionary(arg => arg.Name.LocalName, arg => arg.Value) : null;
        if (variableName is not null)
        {
            if (outArguments is null)
                throw new InvalidDataException();
            return new QueryActionResponseContent(serviceType, variableName, outArguments["return"]);
        }
        return new ActionResponseContent(upnpMethod, serviceType, outArguments);
    }

    private static UpnpError ProcessFaultContent(XElement xElement)
    {
        var faultCode = xElement.Element("faultcode")!.Value;
        if (!"s:Client".Equals(faultCode, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The fault code is not equal to 's:Client'.");

        var faultString = xElement.Element("faultstring")!.Value;
        if (!faultString.Equals("UPnPError", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The fault string is not equal to 'UPnPError'.");

        var detail = xElement.Element("detail");

        var upnpErrorElement = detail?.Element(Utils.UpnpControl1_0Ns + "UPnPError");
        var upnpErrorCode = upnpErrorElement?.Element(Utils.UpnpControl1_0Ns + "errorCode")?.Value ?? throw new InvalidDataException("No UpnpErrorCode found");
        var upnpErrorDescription = upnpErrorElement?.Element(Utils.UpnpControl1_0Ns + "errorDescription")?.Value;

        return new UpnpError(Enum.Parse<UpnpErrorCode>(upnpErrorCode), upnpErrorDescription);
    }

    private static XElement GetBodyChild(XElement responseContentRoot)
    {
        if (!responseContentRoot.Attributes().Where(atr => atr.IsNamespaceDeclaration).Any(atr => atr.Value == Utils.SoapEnvelopeNamespace.NamespaceName))
            throw new InvalidDataException("No SOAP envelope found.");

        var body = responseContentRoot.Element(Utils.SoapEnvelopeNamespace + "Body") ?? throw new InvalidDataException("No SOAP body found.");

        return body.Elements().Single();
    }


    protected virtual void Dispose(bool disposing)
    {
        if (!_isDisposed)
        {
            if (disposing)
                Client.Dispose();

            _isDisposed = true;
        }
    }

    ~ServiceControlPointBase()
    {
        Dispose(disposing: false);
    }

    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }
}
