using System.Text;

namespace UpnpLibrary.Uda;

internal class Upnp1_1DiscoveryMessageBuilder : Upnp1_0DiscoveryMessageBuilder
{
    public Upnp1_1DiscoveryMessageBuilder(string appName, string appVersion)
        : base(appName, appVersion, null, null)
    {
        PrecalculateUserAgent("1.1");
    }

    protected Upnp1_1DiscoveryMessageBuilder(string appName, string appVersion, string friendlyName, Guid? uuid)
        : base(appName, appVersion, friendlyName, uuid)
    {
        PrecalculateUserAgent("1.1");
    }

    protected override void WriteExtensionHeaders(StringBuilder sb)
    {
        // 1. Call base (in case 1.0 ever adds logic, though currently empty)
        base.WriteExtensionHeaders(sb);

        // 2. Add 1.1 specific Header
        if (UserAgentString is not null)
        {
            _ = sb.Append($"USER-AGENT: {UserAgentString}\r\n");
        }
    }
}