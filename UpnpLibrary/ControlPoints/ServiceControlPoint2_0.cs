using System.Net.Http.Headers;
using UpnpLibrary.Uda.Common;
using UpnpLibrary.Uda.Common.SCP;

namespace UpnpLibrary.ControlPoints;

internal class ServiceControlPoint2_0 : ServiceControlPoint1_1
{
    private static readonly ProductInfoHeaderValue UpnpInfo20 = new("UPnP", "2.0");

    public ServiceControlPoint2_0(UpnpService service, ServiceControlPointDefinition definition, HttpClient client, string appName, string appVersion, bool handleClient = false)
        : base(service, definition, client, appName, appVersion, handleClient) { }

    protected override void AddCustomHeaders(HttpRequestMessage request)
    {
        request.Headers.UserAgent.Add(OsInfo);
        request.Headers.UserAgent.Add(UpnpInfo20);
        request.Headers.UserAgent.Add(AppProductInfo);
    }

    protected override void ConfigureSubscriptionHeaders(HttpRequestMessage request, IEnumerable<string>? requestedVariables)
    {
        if (requestedVariables is not null)
        {
            request.Headers.Add("STATEVAR", string.Join(',', requestedVariables));
        }
    }
}