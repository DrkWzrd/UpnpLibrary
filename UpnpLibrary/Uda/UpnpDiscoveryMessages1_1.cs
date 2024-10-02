using System.Net;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text;

namespace UpnpLibrary.Uda;

internal class UpnpDiscoveryMessages1_1 : UpnpDiscoveryMessages
{
    private static readonly ProductInfoHeaderValue UpnpProductInfoHeaderValue = new("UPnP", "1.1");
    private static readonly ProductInfoHeaderValue OSProductInfoHeaderValue;

    static UpnpDiscoveryMessages1_1()
    {
        OSPlatform OSPlatform = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                ? OSPlatform.Windows
                : RuntimeInformation.IsOSPlatform(OSPlatform.Linux)
                ? OSPlatform.Linux
                : RuntimeInformation.IsOSPlatform(OSPlatform.OSX)
                ? OSPlatform.OSX
                : RuntimeInformation.IsOSPlatform(OSPlatform.FreeBSD) ? OSPlatform.FreeBSD : throw new PlatformNotSupportedException();

        var osName = OSPlatform.ToString();
        var osVersion = Environment.OSVersion.Version.ToString(2);

        OSProductInfoHeaderValue = new ProductInfoHeaderValue(osName, osVersion);
    }

    public static UpnpDiscoveryMessages Instance { get; } = new UpnpDiscoveryMessages1_1();

    public override int WriteDiscoveryRequest(Span<byte> buffer, IPEndPoint? hostEP, string searchTarget, string? friendlyName, TimeSpan maxDelay = default, string? cpuuid = null, string? appName = null, string? appVersion = null)
    {
        var message = hostEP is null ? MulticastRequest(searchTarget, maxDelay, appName, appVersion) : UnicastRequest(hostEP, searchTarget, appName, appVersion);
        return Encoding.UTF8.GetBytes(message, buffer);
    }

    private static string MulticastRequest(string searchTarget, TimeSpan maxDelay = default, string? appName = null, string? appVersion = null)
    {
        var request = new HttpRequestMessage()
        {
            Method = new HttpMethod("M-SEARCH"),
            Version = new Version(1, 1),
        };
        AddFirstHeaders(request, Utils.MulticastEndPoint);
        AddMXHeader(request, maxDelay);
        AddSearchTarget(request, searchTarget);
        AddUserAgent(request, OSProductInfoHeaderValue, UpnpProductInfoHeaderValue, appName, appVersion);

        return GetRequestMessage(request);
    }

    private static string UnicastRequest(IPEndPoint hostEP, string searchTarget, string? appName = null, string? appVersion = null)
    {
        var request = new HttpRequestMessage()
        {
            Method = new HttpMethod("M-SEARCH"),
            Version = new Version(1, 1),
        };
        AddFirstHeaders(request, hostEP);
        AddSearchTarget(request, searchTarget);
        AddUserAgent(request, OSProductInfoHeaderValue, UpnpProductInfoHeaderValue, appName, appVersion);

        return GetRequestMessage(request);
    }
}
