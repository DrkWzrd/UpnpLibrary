using System.Net;
using System.Net.Sockets;
using UpnpLibrary.ControlPoints.Actions;
using UpnpLibrary.Uda;
using UpnpLibrary.Uda.Common;
using UpnpLibrary.Uda.Common.Control.Actions;
using UpnpLibrary.Uda.Common.Control.Responses;
using UpnpLibrary.Uda.Common.SCP;

namespace UpnpLibrary.ControlPoints;

internal class ServiceControlPoint1_0 : ServiceControlPointBase
{
    public ServiceControlPoint1_0(UpnpService service, ServiceControlPointDefinition definition, HttpClient client, string appName, string appVersion, bool handleClient = false)
        : base(service, definition, client, appName, appVersion, handleClient) { }

    // 1.0 Restriction: IPv4 only
    protected override void ValidateActionArguments(Uda.Common.Control.Actions.UdaAction action)
    {
        if (action.InArguments?.Values.Any(v => v is IPAddress a && a.AddressFamily != AddressFamily.InterNetwork) ?? false)
        {
            throw new InvalidDataException("UPnP 1.0 only supports IPv4 addresses.");
        }
    }

    // 1.0 Specific: M-POST Fallback
    public override async Task<ActionResponse> SendActionRequestAsync(IAction action, CancellationToken token = default)
    {
        Uda.Common.Control.Actions.UdaAction act = action.GetAction(ServiceType);
        ValidateActionArguments(act);

        HttpRequestMessage request = BuildActionRequest(act);
        HttpResponseMessage response = await Client.SendAsync(request, token);

        if (response.StatusCode == HttpStatusCode.MethodNotAllowed)
        {
            HttpRequestMessage secondRequest = GetSecondHttpRequest(act, request);
            secondRequest.RequestUri = ControlUrl;
            response = await Client.SendAsync(secondRequest, token);
        }

        string? queryName = act is QueryAction qa ? qa.VariableName : null;
        return await ParseActionResponse(response, queryName, token);
    }

    private static HttpRequestMessage GetSecondHttpRequest(Uda.Common.Control.Actions.UdaAction action, HttpRequestMessage original)
    {
        HttpRequestMessage request = new()
        {
            Method = new HttpMethod("M-POST"),
            Content = original.Content
        };

        request.Headers.Add("MAN", $"\"{Utils.SoapEnvelopeNs.NamespaceName}\"; ns=01");
        request.Headers.Add("01-SOAPACTION", $"\"{action.ServiceType}#{action.ActionName}\"");
        return request;
    }
}