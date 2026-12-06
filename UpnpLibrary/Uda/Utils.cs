using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Xml.Linq;
using UpnpLibrary.Uda.Common;
using UpnpLibrary.Uda.Common.Discovery;

namespace UpnpLibrary.Uda;

public static class Utils
{
    public static readonly IPEndPoint MulticastEventingEP = IPEndPoint.Parse("239.255.255.246:7900");
    public static readonly IPEndPoint MulticastEP = IPEndPoint.Parse("239.255.255.250:1900");
    public static readonly IPEndPoint MulticastEPv6 = IPEndPoint.Parse("[ff02::fd]:1900");

    public static readonly XNamespace SoapEnvelopeNs = XNamespace.Get("http://schemas.xmlsoap.org/soap/envelope/");
    public static readonly XNamespace UpnpService1_0Ns = XNamespace.Get("urn:schemas-upnp-org:service-1-0");
    public static readonly XNamespace UpnpControl1_0Ns = XNamespace.Get("urn:schemas-upnp-org:control-1-0");
    public static readonly XNamespace UpnpEvent1_0Ns = XNamespace.Get("urn:schemas-upnp-org:event-1-0");

    // FIX 1: Shared HttpClient to prevent Socket Exhaustion
    private static readonly HttpClient SharedHttpClient = new()
    {
        Timeout = TimeSpan.FromSeconds(10) // Sanity timeout
    };
    private static readonly string[] Separator = ["\r\n", "\r", "\n"];

    public static bool IsValidServiceUrn(string urn)
    {
        // 1.0 devices use urn:schemas-upnp-org, 1.1+ use urn:upnp-org.
        return urn.StartsWith("urn:schemas-upnp-org:service", StringComparison.OrdinalIgnoreCase)
            || urn.StartsWith("urn:upnp-org:service", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsValidDeviceUrn(string urn)
    {
        return urn.StartsWith("urn:schemas-upnp-org:device", StringComparison.OrdinalIgnoreCase)
            || urn.StartsWith("urn:upnp-org:device", StringComparison.OrdinalIgnoreCase);
    }

    internal static async Task<UpnpDescription> GetUpnpDescription(UpnpDiscoveryMessage message, CancellationToken token = default)
    {
        XDocument? descriptionDoc = await GetUpnpDescriptionDocumentAsync(message, token);
        if (descriptionDoc is null || descriptionDoc.Root is null)
            throw new InvalidDataException("Empty Description Document");

        string baseUrl = message.GetSafestLocation().GetLeftPart(UriPartial.Authority);
        return UpnpDescription.Parse(descriptionDoc.Root, baseUrl);
    }

    private static async Task<XDocument> GetUpnpDescriptionDocumentAsync(UpnpDiscoveryMessage message, CancellationToken token = default)
    {
        // FIX 1: Use shared client. Headers must be cleared per request or just not set at all if default.
        Uri location = message.GetSafestLocation();
        ValidateFetchLocation(location);

        // Stream is automatically disposed by XDocument.LoadAsync internally, 
        // but we use 'using' on the response to ensure headers/content cleanup.
        using HttpResponseMessage response = await SharedHttpClient.GetAsync(location, HttpCompletionOption.ResponseHeadersRead, token);
        _ = response.EnsureSuccessStatusCode();

        using Stream stream = await response.Content.ReadAsStreamAsync(token);
        return await XDocument.LoadAsync(stream, LoadOptions.None, token);
    }

    internal static UpnpDiscoveryMessage? ProcessUdpReceiveResult(UdpReceiveResult result)
    {
        if (result.Buffer.Length == 0) return null;

        string message = Encoding.UTF8.GetString(result.Buffer);

        // FIX 3: Explicit split on CR and LF to handle Windows/Linux interoperability safely
        string[] lines = message.Split(Separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (lines.Length == 0) return null;

        string firstLine = lines[0].ToUpperInvariant();

        try
        {
            if (firstLine.Contains("HTTP/1.1 200 OK"))
                return new UpnpDiscoveryMessage(GetDiscoveryResponse(lines));

            if (firstLine.StartsWith("NOTIFY"))
                return new UpnpDiscoveryMessage(GetAdvertisementMessage(lines));
        }
        catch
        {
            // FIX 2: Swallow parsing exceptions here. 
            // In UDP multicast, one bad packet should not crash the listener loop.
            return null;
        }

        return null;
    }

    // Helper to parse headers safely without LINQ allocations
    private static Dictionary<string, string> ParseHeaders(IEnumerable<string> lines)
    {
        Dictionary<string, string> dict = new(StringComparer.InvariantCultureIgnoreCase);
        // Skip first line (HTTP verb)
        foreach (string? line in lines.Skip(1))
        {
            int separatorIndex = line.IndexOf(':');
            if (separatorIndex > 0)
            {
                string key = line[..separatorIndex].Trim();
                string value = line[(separatorIndex + 1)..].Trim();
                // UPnP headers are case-insensitive, last one wins or we ignore duplicates depending on spec.
                // Dictionary indexer overwrites, which is generally fine.
                dict[key] = value;
            }
        }
        return dict;
    }

    internal static UpnpAdvertisementMessage GetAdvertisementMessage(IEnumerable<string> lines)
    {
        Dictionary<string, string> headers = ParseHeaders(lines);

        // Safely parse NTS
        if (!headers.TryGetValue("NTS", out string? ntsStr))
            throw new InvalidDataException("Missing or invalid NTS");

        NotificationSubType nts = (NotificationSubType)ntsStr;

        if (nts == NotificationSubType.ByeBye)
            return GetByeByeMessage(headers);

        // Parse SERVER for version
        string upnpVersion = "1.0"; // Default
        if (headers.TryGetValue("SERVER", out string? server))
        {
            upnpVersion = ExtractVersionFromServerHeader(server);
        }

        // Cache-Control
        if (!headers.TryGetValue("CACHE-CONTROL", out string? cc) || !TryGetMaxAge(cc, out TimeSpan maxAge))
            throw new InvalidDataException("Invalid Cache-Control");

        if (!headers.TryGetValue("LOCATION", out string? locStr) || !Uri.TryCreate(locStr, UriKind.Absolute, out Uri? location))
            throw new InvalidDataException("Invalid Location");

        string nt = headers.GetValueOrDefault("NT", "");
        string usn = headers.GetValueOrDefault("USN", "");

        // 1.0 Fallback
        if (upnpVersion == "1.0")
            return new UpnpAdvertisementMessage(maxAge, DateTimeOffset.Now, location, nt, nts, server, usn, null, null, null, null, null);

        // Parse Integers Safely
        int? bootId = TryParseInt(headers, "BOOTID.UPNP.ORG");
        int? configId = TryParseInt(headers, "CONFIGID.UPNP.ORG");
        ushort? searchPort = TryParseUShort(headers, "SEARCHPORT.UPNP.ORG");

        if (upnpVersion == "1.1")
            return new UpnpAdvertisementMessage(maxAge, DateTimeOffset.Now, location, nt, nts, server, usn, bootId, configId, null, searchPort, null);

        // 2.0 Logic
        int? nextBootId = nts == NotificationSubType.Update ? TryParseInt(headers, "NEXTBOOTID.UPNP.ORG") : null;

        Uri? sLocation = null;
        if (headers.TryGetValue("SECURELOCATION.UPNP.ORG", out string? sLocStr))
        {
            sLocation = Uri.TryCreate(sLocStr, UriKind.Absolute, out Uri? tempUri) && tempUri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
                ? tempUri
                : throw new InvalidDataException("Invalid SecureLocation");
        }

        return new UpnpAdvertisementMessage(maxAge, DateTimeOffset.Now, location, nt, nts, server, usn, bootId, configId, nextBootId, searchPort, sLocation);
    }

    private static UpnpAdvertisementMessage GetByeByeMessage(Dictionary<string, string> headers)
    {
        string nt = headers.GetValueOrDefault("NT", "");
        string usn = headers.GetValueOrDefault("USN", "");
        int? bootId = TryParseInt(headers, "BOOTID.UPNP.ORG");
        int? configId = TryParseInt(headers, "CONFIGID.UPNP.ORG");

        return new UpnpAdvertisementMessage(null, DateTimeOffset.Now, null, nt, NotificationSubType.ByeBye, null, usn, bootId, configId, null, null, null);
    }

    internal static UpnpDiscoveryResponse GetDiscoveryResponse(IEnumerable<string> lines)
    {
        Dictionary<string, string> headers = ParseHeaders(lines);

        string server = headers.GetValueOrDefault("SERVER", "");
        string upnpVersion = ExtractVersionFromServerHeader(server);

        if (!headers.TryGetValue("CACHE-CONTROL", out string? cc) || !TryGetMaxAge(cc, out TimeSpan maxAge))
            throw new InvalidDataException("Invalid Cache-Control");

        DateTimeOffset date = headers.TryGetValue("DATE", out string? dt) && DateTimeOffset.TryParse(dt, out DateTimeOffset parsedDt) ? parsedDt : DateTimeOffset.Now;

        if (!headers.TryGetValue("LOCATION", out string? locStr) || !Uri.TryCreate(locStr, UriKind.Absolute, out Uri? location))
            throw new InvalidDataException("Invalid Location");

        string st = headers.GetValueOrDefault("ST", "");
        string usn = headers.GetValueOrDefault("USN", "");

        if (upnpVersion == "1.0")
            return new UpnpDiscoveryResponse(maxAge, date, location, server, st, usn, null, null, null, null);

        int? bootId = TryParseInt(headers, "BOOTID.UPNP.ORG");
        int? configId = TryParseInt(headers, "CONFIGID.UPNP.ORG");
        ushort? searchPort = TryParseUShort(headers, "SEARCHPORT.UPNP.ORG");

        if (upnpVersion == "1.1")
            return new UpnpDiscoveryResponse(maxAge, date, location, server, st, usn, null, bootId, configId, searchPort);

        Uri? sLocation = null;
        if (headers.TryGetValue("SECURELOCATION.UPNP.ORG", out string? sLocStr))
        {
            sLocation = Uri.TryCreate(sLocStr, UriKind.Absolute, out Uri? tempUri) && tempUri.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
                ? tempUri
                : throw new InvalidDataException();
        }

        return new UpnpDiscoveryResponse(maxAge, date, location, server, st, usn, sLocation, bootId, configId, searchPort);
    }

    // Blocks untrusted destinations: only http(s) and no loopback/link-local
    // addresses (e.g. the 169.254.169.254 cloud metadata endpoint).
    private static void ValidateFetchLocation(Uri location)
    {
        if (location.Scheme != Uri.UriSchemeHttp && location.Scheme != Uri.UriSchemeHttps)
            throw new InvalidDataException($"Unsupported location scheme: {location.Scheme}");

        if (location.HostNameType == UriHostNameType.IPv4 &&
            IPAddress.TryParse(location.Host, out IPAddress? ip) &&
            (ip.Equals(IPAddress.Loopback) || IsLinkLocal(ip)))
        {
            throw new InvalidDataException($"Restricted location address: {location}");
        }
    }

    private static bool IsLinkLocal(IPAddress ip)
    {
        ReadOnlySpan<byte> b = ip.GetAddressBytes();
        return b[0] == 169 && b[1] == 254;
    }

    // --- Safe Parsing Helpers ---

    private static string ExtractVersionFromServerHeader(string? server)
    {
        if (string.IsNullOrWhiteSpace(server)) return "1.0";
        try
        {
            // Expected format: OS/Ver UPnP/1.1 Product/Ver
            string[] parts = server.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            foreach (string part in parts)
            {
                if (part.StartsWith("UPnP/", StringComparison.OrdinalIgnoreCase))
                {
                    return part.Split('/')[1];
                }
            }
        }
        catch { }
        return "1.0";
    }

    private static bool TryGetMaxAge(string cacheControl, out TimeSpan maxAge)
    {
        maxAge = default;
        if (string.IsNullOrEmpty(cacheControl)) return false;

        string[] parts = cacheControl.Split('=', StringSplitOptions.TrimEntries);
        if (parts.Length < 2) return false;

        if (int.TryParse(parts[1], out int seconds))
        {
            maxAge = TimeSpan.FromSeconds(seconds);
            return true;
        }
        return false;
    }

    private static int? TryParseInt(Dictionary<string, string> h, string key)
    {
        return h.TryGetValue(key, out string? val) && int.TryParse(val, out int result) ? result : null;
    }

    private static ushort? TryParseUShort(Dictionary<string, string> h, string key)
    {
        return h.TryGetValue(key, out string? val) && ushort.TryParse(val, out ushort result) ? result : null;
    }
}