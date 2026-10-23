using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using UpnpLibrary.Uda.Common;
using UpnpLibrary.Uda.Common.SCP;

namespace UpnpLibrary.ControlPoints;

internal class ServiceControlPoint1_1 : ServiceControlPointBase
{
    private static readonly ProductInfoHeaderValue UpnpInfo = new("UPnP", "1.1");
    protected static readonly ProductInfoHeaderValue OsInfo;

    static ServiceControlPoint1_1()
    {
        OSPlatform? osPlatform = GetOSPlatform();

        string osName = osPlatform?.ToString() ?? "UnknownOS";
        string osVersion = Environment.OSVersion.Version.ToString(2);
        OsInfo = new ProductInfoHeaderValue(osName, osVersion);
    }

    public ServiceControlPoint1_1(UpnpService service, ServiceControlPointDefinition definition, HttpClient client, string appName, string appVersion, bool handleClient = false)
        : base(service, definition, client, appName, appVersion, handleClient) { }

    // 1.1 supports IPv4 and IPv6
    protected override void ValidateActionArguments(Uda.Common.Control.Actions.UdaAction action)
    {
        if (action.InArguments?.Values.Any(v => v is IPAddress a &&
            a.AddressFamily != AddressFamily.InterNetwork &&
            a.AddressFamily != AddressFamily.InterNetworkV6) ?? false)
        {
            throw new InvalidDataException("IP Address family not supported.");
        }
    }

    protected override void AddCustomHeaders(HttpRequestMessage request)
    {
        request.Headers.UserAgent.Add(OsInfo);
        request.Headers.UserAgent.Add(UpnpInfo);
        request.Headers.UserAgent.Add(AppProductInfo);
    }

    protected static OSPlatform? GetOSPlatform()
    {
        return RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                ? OSPlatform.Windows
                : RuntimeInformation.IsOSPlatform(OSPlatform.Linux)
                ? OSPlatform.Linux
                : RuntimeInformation.IsOSPlatform(OSPlatform.OSX)
                ? OSPlatform.OSX
                : RuntimeInformation.IsOSPlatform(OSPlatform.FreeBSD)
                ? OSPlatform.FreeBSD
                : null;
    }
}