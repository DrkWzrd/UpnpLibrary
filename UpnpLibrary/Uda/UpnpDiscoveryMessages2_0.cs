using System.Net;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text;

namespace UpnpLibrary.Uda;

internal class UpnpDiscoveryMessages2_0 : UpnpDiscoveryMessages
{

    private static readonly ProductInfoHeaderValue UpnpProductInfoHeaderValue = new("UPnP", "2.0");
    private static readonly ProductInfoHeaderValue OSProductInfoHeaderValue;

    static UpnpDiscoveryMessages2_0()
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

    public static UpnpDiscoveryMessages Instance { get; } = new UpnpDiscoveryMessages2_0();

    public override int WriteDiscoveryRequest(Span<byte> buffer, IPEndPoint? hostEP, string searchTarget, string? friendlyName, TimeSpan maxDelay = default, string? cpuuid = null, string? appName = null, string? appVersion = null)
    {
        var message = hostEP is null
            ? MulticastRequest(searchTarget, friendlyName, maxDelay, cpuuid, appName, appVersion)
            : UnicastRequest(hostEP, searchTarget, appName, appVersion);
        return Encoding.UTF8.GetBytes(message, buffer);
    }

    private static string MulticastRequest(string searchTarget, string? friendlyName, TimeSpan maxDelay, string? cpuuid, string? appName, string? appVersion)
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
        request.Headers.Add("CPFN.UPNP.ORG", friendlyName ?? AppDomain.CurrentDomain.FriendlyName);
        if (cpuuid is not null)
        {
            request.Headers.Add("CPUUID.UPNP.ORG", cpuuid.StartsWith("uuid", StringComparison.OrdinalIgnoreCase) ? cpuuid : $"uuid:{cpuuid}");
        }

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
