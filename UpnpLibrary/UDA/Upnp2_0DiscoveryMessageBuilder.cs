using System.Text;

namespace UpnpLibrary.Uda;

internal class Upnp2_0DiscoveryMessageBuilder : Upnp1_1DiscoveryMessageBuilder
{
    public Upnp2_0DiscoveryMessageBuilder(string appName, string appVersion, string friendlyName, Guid? cpuuid)
        : base(appName, appVersion, friendlyName, cpuuid)
    {
        PrecalculateUserAgent("2.0");
    }

    protected override void WriteExtensionHeaders(StringBuilder sb)
    {
        // 1. Call base (writes USER-AGENT)
        base.WriteExtensionHeaders(sb);

        // 2. Add 2.0 specific Headers
        // Note: These are usually for Multicast, but the spec permits them in general.
        // If you want to restrict them to multicast only, you'd need to pass the `hostEP` 
        // down to this method, but usually it's harmless to include them.
        _ = sb.Append($"CPFN.UPNP.ORG: {FriendlyName ?? throw new InvalidOperationException()}\r\n");

        if (Uuid.HasValue)
            _ = sb.Append($"CPUUID.UPNP.ORG: uuid:{Uuid}\r\n");
    }
}