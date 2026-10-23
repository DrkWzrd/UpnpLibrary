using System.Collections.Immutable;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Mime;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using UpnpLibrary.ControlPoints.Actions;
using UpnpLibrary.Uda;
using UpnpLibrary.Uda.Common;
using UpnpLibrary.Uda.Common.Control.Actions;
using UpnpLibrary.Uda.Common.Control.Responses;
using UpnpLibrary.Uda.Common.Control.Responses.Contents;
using UpnpLibrary.Uda.Common.Error;
using UpnpLibrary.Uda.Common.Eventing.Responses;
using UpnpLibrary.Uda.Common.SCP;

namespace UpnpLibrary.ControlPoints;

internal abstract partial class ServiceControlPointBase : IServiceControlPoint
{

    [GeneratedRegex(@"Second-(\d+)", RegexOptions.IgnoreCase | RegexOptions.Compiled)]
    private static partial Regex TimeoutRegex { get; }

    private readonly bool _handleClient;

    protected HttpClient Client { get; } // Changed to readonly, injected
    protected Uri ControlUrl { get; }
    protected Uri? EventUrl { get; }
    protected ProductInfoHeaderValue AppProductInfo { get; }

    public UpnpType ServiceType { get; }
    public ServiceControlPointDefinition Definition { get; }

    protected ServiceControlPointBase(UpnpService service, ServiceControlPointDefinition definition, HttpClient client, string appName, string appVersion, bool handleClient = false)
    {
        _handleClient = handleClient;
        Client = client; // Injected via factory
        Definition = definition;
        ServiceType = service.ServiceType;
        ControlUrl = service.ControlUrl;
        AppProductInfo = new ProductInfoHeaderValue(appName, appVersion);

        bool eventing = definition.ServiceStateTable.Any(var => var.SendEvents);
        EventUrl = eventing ? service.EventSubUrl : null;
    }

    // --- Virtual Hooks for Version Specifics ---
    protected virtual void ValidateActionArguments(Uda.Common.Control.Actions.UdaAction action) { }
    protected virtual void AddCustomHeaders(HttpRequestMessage request) { }
    protected virtual void ConfigureSubscriptionHeaders(HttpRequestMessage request, IEnumerable<string>? requestedVariables) { }

    // --- Core Action Logic ---
    public virtual async Task<ActionResponse> SendActionRequestAsync(IAction action, CancellationToken token = default)
    {
        Uda.Common.Control.Actions.UdaAction act = action.GetAction(ServiceType);
        ValidateActionArguments(act);

        HttpRequestMessage request = BuildActionRequest(act);
        HttpResponseMessage response = await Client.SendAsync(request, token);

        string? queryName = act is QueryAction qa ? qa.VariableName : null;
        return await ParseActionResponse(response, queryName, token);
    }

    // --- Core Eventing Logic ---
    public virtual async Task<UpnpEventSuscriptionResponse> SendSubscriptionRequestAsync(IUpnpEventNotificationListener listener, TimeSpan timeout, IEnumerable<string>? requestedVariables = null, CancellationToken token = default)
    {
        if (EventUrl is null) throw new NotSupportedException("Service does not support eventing.");
        if (listener.IsListening) throw new InvalidOperationException("Listener is already active.");

        HttpRequestMessage request = new()
        {
            Method = new("SUBSCRIBE"),
            RequestUri = EventUrl
        };
        request.Headers.Add("CALLBACK", listener.CallbackUrl.ToString());
        request.Headers.Add("NT", "upnp:event");
        request.Headers.Add("TIMEOUT", $"Second-{(int)timeout.TotalSeconds}");

        AddCustomHeaders(request);
        ConfigureSubscriptionHeaders(request, requestedVariables);

        HttpResponseMessage response = await Client.SendAsync(request, token);
        UpnpEventSuscriptionResponse subResponse = ParseSubscriptionResponse(response, requestedVariables is not null);

        if (response.IsSuccessStatusCode && subResponse.SuscriptionIdentifier is not null && subResponse.TimeOut is not null)
        {
            await listener.StartListeningAsync(subResponse.SuscriptionIdentifier, subResponse.TimeOut.Value, token);
        }
        return subResponse;
    }

    public virtual async Task<UpnpEventSuscriptionResponse> SendSubscriptionRenewalRequestAsync(IUpnpEventNotificationListener listener, TimeSpan timeout, CancellationToken token = default)
    {
        if (EventUrl is null) throw new NotSupportedException();
        if (!listener.IsListening) throw new InvalidOperationException();

        HttpRequestMessage request = new()
        {
            Method = new("SUBSCRIBE"),
            RequestUri = EventUrl
        };
        request.Headers.Add("SID", listener.SubscriptionIdentifier);
        request.Headers.Add("TIMEOUT", $"Second-{(int)timeout.TotalSeconds}");

        AddCustomHeaders(request);

        HttpResponseMessage response = await Client.SendAsync(request, token);
        UpnpEventSuscriptionResponse subResponse = ParseSubscriptionResponse(response, false);

        if (response.IsSuccessStatusCode && subResponse.TimeOut is not null)
            await listener.RefreshListeningAsync(subResponse.TimeOut.Value, token);

        return subResponse;
    }

    public virtual async Task<bool> SendUnsubscriptionRequestAsync(IUpnpEventNotificationListener listener, CancellationToken token = default)
    {
        if (EventUrl is null) throw new NotSupportedException();
        if (!listener.IsListening) throw new InvalidOperationException();

        HttpRequestMessage request = new()
        {
            Method = new("UNSUBSCRIBE"),
            RequestUri = EventUrl
        };
        request.Headers.Add("SID", listener.SubscriptionIdentifier);

        AddCustomHeaders(request);

        HttpResponseMessage response = await Client.SendAsync(request, token);
        if (response.IsSuccessStatusCode)
            await listener.StopListeningAsync();

        return response.IsSuccessStatusCode;
    }

    // --- Helpers ---

    protected HttpRequestMessage BuildActionRequest(Uda.Common.Control.Actions.UdaAction action)
    {
        HttpRequestMessage request = new(HttpMethod.Post, ControlUrl)
        {
            Content = BuildContent(action)
        };
        // Header cleaning logic removed; create new Request per call is safer
        request.Headers.Add("SOAPACTION", $"\"{action.ServiceType}#{action.ActionName}\"");
        AddCustomHeaders(request);
        return request;
    }

    private static StringContent BuildContent(Uda.Common.Control.Actions.UdaAction action)
    {
        string contentBody = action.ActionName == "QueryStateVariable"
            ? GetSoapEnvelopeBodyQuery(action.InArguments?["varName"] ?? throw new InvalidOperationException())
            : GetSoapEnvelopeBody(action);

        string content = $"""
            <?xml version="1.0" encoding="{Encoding.UTF8.WebName}"?>
            <s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/" s:encodingStyle="http://schemas.xmlsoap.org/soap/encoding/">
            <s:Body>
            <u:{action.ActionName} xmlns:u="{action.ServiceType}">
            {contentBody}
            </u:{action.ActionName}>
            </s:Body>
            </s:Envelope>
            """;
        return new StringContent(content, Encoding.UTF8, MediaTypeNames.Text.Xml);
    }

    protected static UpnpEventSuscriptionResponse ParseSubscriptionResponse(HttpResponseMessage response, bool stateVarCsvUsed)
    {
        string server = response.Headers.Server?.ToString() ?? "Unknown";
        DateTimeOffset date = response.Headers.Date ?? DateTimeOffset.Now;

        string? sid = null;
        TimeSpan? timeout = null;

        if (response.IsSuccessStatusCode)
        {
            sid = response.Headers.TryGetValues("SID", out IEnumerable<string>? sids) ? sids.FirstOrDefault() : null;

            if (response.Headers.TryGetValues("TIMEOUT", out IEnumerable<string>? timeouts) && timeouts is not null)
            {
                Match match = TimeoutRegex.Match(timeouts.First());
                if (match.Success && int.TryParse(match.Groups[1].Value, out int seconds))
                {
                    timeout = TimeSpan.FromSeconds(seconds);
                }
            }
        }

        ImmutableArray<string>? acceptedVars = stateVarCsvUsed && response.Headers.TryGetValues("ACCEPTED-STATEVAR", out IEnumerable<string>? vars)
            ? vars.FirstOrDefault()?.Split(',').Select(s => s.Trim()).ToImmutableArray()
            : null;

        return new UpnpEventSuscriptionResponse(response.StatusCode, response.ReasonPhrase, date, server, sid, timeout, acceptedVars);
    }

    protected static async Task<ActionResponse> ParseActionResponse(HttpResponseMessage response, string? variableName, CancellationToken token)
    {
        bool isError = response.StatusCode == HttpStatusCode.InternalServerError;

        DateTimeOffset date = response.Headers.Date ?? DateTimeOffset.Now;
        string server = response.Headers.Server?.ToString() ?? "Unknown";

        // Many real-world devices omit Content-Type or its charset; only
        // reject when a non-XML media type is explicitly declared.
        // Many real-world devices omit Content-Type or its charset; only
        // reject when a non-XML media type is explicitly declared.
        if (response.Content.Headers.ContentType?.MediaType is string mediaType
            && !mediaType.Contains(MediaTypeNames.Text.Xml, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException();

        Stream stream = await response.Content.ReadAsStreamAsync(token);
        XDocument xmlContent = await XDocument.LoadAsync(stream, LoadOptions.None, token);
        if (xmlContent.Root is null)
            // If the body was empty (0 length), this will fail or Root will be null.
            throw new InvalidDataException();

        ActionResponseContent content = GetActionResponseContent(xmlContent.Root, variableName, isError);
        return new ActionResponse(date, server, content);
    }

    protected static ActionResponseContent GetActionResponseContent(XElement root, string? variableName, bool isHttpError)
    {
        XElement child = GetBodyChild(root);
        return ParseCore(child, variableName, isHttpError);
    }

    private static string GetSoapEnvelopeBodyQuery(object varName)
    {
        return $"""
                <u:varName>{varName}</u:varName>

                """;
    }

    private static string GetSoapEnvelopeBody(Uda.Common.Control.Actions.UdaAction action)
    {
        StringBuilder builder = new(256);
        XmlWriterSettings settings = new()
        {
            ConformanceLevel = ConformanceLevel.Fragment,
            Indent = true,
        };
        using (XmlWriter writer = XmlWriter.Create(builder, settings))
        {
            if (action.InArguments is not null)
            {
                foreach (KeyValuePair<string, object> kvp in action.InArguments)
                    writer.WriteElementString(kvp.Key, GetStringValue(kvp.Value));
            }
        }
        return builder.ToString();
    }

    private static string GetStringValue(object? obj)
    {
        return obj switch
        {
            ConnectionProtocol cp => cp.ToString().ToUpper(),
            TimeSpan ts => ts.TotalSeconds.ToString("0"),
            bool b => b ? "1" : "0",
            _ => obj?.ToString() ?? string.Empty
        };
    }

    private static ActionResponseContent ParseCore(XElement xElement, string? variableName, bool isHttpError)
    {
        if (isHttpError)
            return new ActionResponseContent(ProcessFaultContent(xElement));

        IEnumerable<XAttribute> serviceTypesNamespaces = xElement.Attributes().Where(atr => atr.IsNamespaceDeclaration && Utils.IsValidServiceUrn(atr.Value));
        if (!serviceTypesNamespaces.Any())
            throw new InvalidDataException("No valid serviceType found");

        string upnpMethod = xElement.Name.LocalName.Replace("Response", "", StringComparison.InvariantCultureIgnoreCase);
        string serviceType = serviceTypesNamespaces.First().Value ?? throw new InvalidDataException("No valid serviceType found");

        Dictionary<string, string>? outArguments = xElement.Elements().Any() ? xElement.Elements().ToDictionary(arg => arg.Name.LocalName, arg => arg.Value) : null;
        return variableName is not null
            ? outArguments is null
                ? throw new InvalidDataException()
                : (ActionResponseContent)new QueryActionResponseContent(serviceType, variableName, outArguments["return"])
            : new ActionResponseContent(upnpMethod, serviceType, outArguments);
    }

    private static UpnpError ProcessFaultContent(XElement xElement)
    {
        // Fault elements live in the SOAP envelope namespace, so look up by local name.
        string faultCode = xElement.Elements().FirstOrDefault(e => e.Name.LocalName == "faultcode")?.Value ?? throw new InvalidDataException("No faultcode found");
        if (!"s:Client".Equals(faultCode, StringComparison.InvariantCultureIgnoreCase))
            throw new InvalidDataException();

        string faultString = xElement.Elements().FirstOrDefault(e => e.Name.LocalName == "faultstring")?.Value ?? throw new InvalidDataException("No faultstring found");
        if (!faultString.Equals("UPnPError", StringComparison.InvariantCultureIgnoreCase))
            throw new InvalidDataException();

        XElement? detail = xElement.Elements().FirstOrDefault(e => e.Name.LocalName == "detail");

        XElement? upnpErrorElement = detail?.Element(Utils.UpnpControl1_0Ns + "UPnPError");
        string upnpErrorCode = upnpErrorElement?.Element(Utils.UpnpControl1_0Ns + "errorCode")?.Value ?? throw new InvalidDataException("No UpnpErrorCode found");
        string? upnpErrorDescription = upnpErrorElement?.Element(Utils.UpnpControl1_0Ns + "errorDescription")?.Value;

        return new UpnpError(int.Parse(upnpErrorCode), upnpErrorDescription);
    }

    private static XElement GetBodyChild(XElement responseContentRoot)
    {
        if (!responseContentRoot.Attributes().Where(atr => atr.IsNamespaceDeclaration).Any(atr => atr.Value == Utils.SoapEnvelopeNs.NamespaceName))
            throw new InvalidDataException("No SOAP envelope found");

        XElement body = responseContentRoot.Element(Utils.SoapEnvelopeNs + "Body") ?? throw new InvalidDataException("No SOAP body found");

        return body.Elements().FirstOrDefault() ?? throw new InvalidDataException("Empty SOAP body");
    }

    public void Dispose()
    {
        if (_handleClient)
            Client.Dispose();

        GC.SuppressFinalize(this);
    }
}