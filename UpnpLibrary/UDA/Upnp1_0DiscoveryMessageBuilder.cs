using System.Net;
using System.Text;

namespace UpnpLibrary.Uda;

internal class Upnp1_0DiscoveryMessageBuilder : UpnpDiscoveryMessageBuilder
{
    public Upnp1_0DiscoveryMessageBuilder() : base(null, null, null, null) { }

    protected Upnp1_0DiscoveryMessageBuilder(string? appName, string? appVersion, string? friendlyName, Guid? uuid)
        : base(appName, appVersion, friendlyName, uuid) { }

    public override bool TryWriteDiscoveryRequest(Span<byte> buffer, IPEndPoint? hostEP, string searchTarget, TimeSpan maxDelay, out int bytesWritten)
    {
        StringBuilder sb = new();

        // 1. Standard UPnP 1.0 Headers
        _ = sb.Append("M-SEARCH * HTTP/1.1\r\n");
        _ = sb.Append($"HOST: {GetHostHeader(hostEP)}\r\n");
        _ = sb.Append($"MAN: {SsdpDiscoverMan}\r\n");
        _ = sb.Append($"MX: {GetMxSeconds(maxDelay)}\r\n");
        _ = sb.Append($"ST: {searchTarget}\r\n");

        // 2. Extension Point (Overridden by 1.1 and 2.0)
        WriteExtensionHeaders(sb);

        // 3. End of Message
        _ = sb.Append("\r\n");

        return Encoding.UTF8.TryGetBytes(sb.ToString(), buffer, out bytesWritten);
    }

    protected virtual void WriteExtensionHeaders(StringBuilder sb)
    {
        // 1.0 has no extra headers.
    }
}