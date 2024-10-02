using System.Net;
using System.Text;

namespace UpnpLibrary.Uda;

internal class UpnpDiscoveryMessages1_0 : UpnpDiscoveryMessages
{

    public static UpnpDiscoveryMessages Instance { get; } = new UpnpDiscoveryMessages1_0();

    public override int WriteDiscoveryRequest(Span<byte> buffer, IPEndPoint? hostEP, string searchTarget, string? friendlyName, TimeSpan maxDelay = default, string? cpuuid = null, string? appName = null, string? appVersion = null)
    {
        if (maxDelay.TotalSeconds < 1)
            maxDelay = TimeSpan.FromSeconds(1);

        var request = new HttpRequestMessage()
        {
            Method = new HttpMethod("M-SEARCH"),
            Version = new Version(1, 1),
        };
        AddFirstHeaders(request, Utils.MulticastEndPoint);
        AddMXHeader(request, maxDelay);
        AddSearchTarget(request, searchTarget);

        return Encoding.UTF8.GetBytes(GetRequestMessage(request), buffer);
    }


}
