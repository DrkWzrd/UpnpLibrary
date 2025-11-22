using System.Net;
using System.Runtime.InteropServices;

internal abstract class UpnpDiscoveryMessageBuilder
{
    protected const string MulticastHost = "239.255.255.250:1900";
    protected const string SsdpDiscoverMan = "\"ssdp:discover\"";

    protected string? AppName { get; }
    protected string? AppVersion { get; }
    protected string? FriendlyName { get; }
    protected Guid? Uuid { get; }

    protected string? UserAgentString { get; private set; }

    protected UpnpDiscoveryMessageBuilder(string? appName, string? appVersion, string? friendlyName, Guid? uuid)
    {
        AppName = appName;
        AppVersion = appVersion;
        FriendlyName = friendlyName;
        Uuid = uuid;
    }

    public abstract bool TryWriteDiscoveryRequest(Span<byte> buffer, IPEndPoint? hostEP, string searchTarget, TimeSpan maxDelay, out int bytesWritten);

    protected void PrecalculateUserAgent(string upnpVersion)
    {
        if (AppName is null || AppVersion is null) return;
        UserAgentString = $"{GetOsName()}/{GetOsVersion()} UPnP/{upnpVersion} {AppName}/{AppVersion}";
    }

    protected static string GetHostHeader(IPEndPoint? ep)
    {
        return ep is null ? MulticastHost : ep.ToString();
    }

    protected static int GetMxSeconds(TimeSpan maxDelay)
    {
        return int.Max(1, (int)maxDelay.TotalSeconds);
    }

    private static string GetOsName()
    {
        return RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
            ? "Windows"
            : RuntimeInformation.IsOSPlatform(OSPlatform.Linux)
            ? "Linux"
            : RuntimeInformation.IsOSPlatform(OSPlatform.OSX)
            ? "OSX"
            : RuntimeInformation.IsOSPlatform(OSPlatform.FreeBSD) ? "FreeBSD" : "UnknownOS";
    }

    private static string GetOsVersion()
    {
        return Environment.OSVersion.Version.ToString(2);
    }
}