using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Xml.Linq;
using UpnpLibrary.Uda.Common;
using UpnpLibrary.Uda.Common.Discovery;

namespace UpnpLibrary;

public static class Utils
{
    private const ushort MinimumAllowedReplyTcpPort = 1;
    private const ushort MaximumAllowedReplyTcpPort = ushort.MaxValue;

    private static readonly IEnumerable<int> PotentialPorts = Enumerable.Range(MinimumAllowedReplyTcpPort, MaximumAllowedReplyTcpPort - MinimumAllowedReplyTcpPort);

    public static readonly IPEndPoint MulticastEventingEndPoint = IPEndPoint.Parse("239.255.255.246:7900");
    public static readonly IPEndPoint MulticastEndPoint = IPEndPoint.Parse("239.255.255.250:1900");

    public static readonly XNamespace SoapEnvelopeNamespace = XNamespace.Get("http://schemas.xmlsoap.org/soap/envelope/");

    public static readonly XNamespace UpnpService1_0Ns = XNamespace.Get("urn:schemas-upnp-org:service-1-0");
    public static readonly XNamespace UpnpControl1_0Ns = XNamespace.Get("urn:schemas-upnp-org:control-1-0");
    public static readonly XNamespace UpnpEvent1_0Ns = XNamespace.Get("urn:schemas-upnp-org:event-1-0");

    public static bool IsValidServiceUrn(string urn)
    {
        return urn.StartsWith("urn:schemas-upnp-org:service");
    }

    public static bool IsValidDeviceUrn(string urn)
    {
        return urn.StartsWith("urn:schemas-upnp-org:device");
    }

    internal static string GetUpnpVersionFromServer(string server)
    {
        var products = server.Split(' ');
        var upnpProduct = products.First(p => p.StartsWith("UPnP", StringComparison.OrdinalIgnoreCase));
        return upnpProduct.Split('/')[1];
    }

    internal static ushort GetValidReplyTcpPort()
    {
        var startingPort = MinimumAllowedReplyTcpPort;
        var ipProperties = IPGlobalProperties.GetIPGlobalProperties();

        var tcpConnections = ipProperties.GetActiveTcpConnections();
        var tcpListeners = ipProperties.GetActiveTcpListeners();

        var tcpConnectionsPorts = tcpConnections.Select(c => c.LocalEndPoint.Port).Where(p => p >= startingPort);
        var tcpListenersPorts = tcpListeners.Select(l => l.Port).Where(p => p >= startingPort);

        var usedPorts = tcpConnectionsPorts.Union(tcpListenersPorts);
        var validPorts = PotentialPorts.Except(usedPorts);
        return (ushort)validPorts.Min();
    }

    internal static async Task<UpnpDescription> GetUpnpDescriptionAsync(UpnpDiscoveryMessage message, CancellationToken token = default)
    {
        var descriptionDoc = await GetUpnpDescriptionDocumentAsync(message, token);
        if (descriptionDoc is null || descriptionDoc.Root is null)
            throw new InvalidDataException();
        var baseUrl = message.GetSafestLocation().GetLeftPart(UriPartial.Authority);
        return UpnpDescription.Parse(descriptionDoc.Root, baseUrl);
    }

    private static async Task<XDocument> GetUpnpDescriptionDocumentAsync(UpnpDiscoveryMessage message, CancellationToken token = default)
    {
        using var hClient = new HttpClient();
        hClient.DefaultRequestHeaders.Clear();
        var location = message.GetSafestLocation();
        var upnpdXmlStream = await hClient.GetStreamAsync(location, token);
        var xDoc = await XDocument.LoadAsync(upnpdXmlStream, LoadOptions.None, token);
        return xDoc;
    }

    internal static UpnpDiscoveryMessage? ProcessUdpReceiveResult(UdpReceiveResult result)
    {
        if (result.Buffer.Length == 0)
            throw new InvalidDataException("Received empty UDP message.");

        var message = Encoding.UTF8.GetString(result.Buffer);
        message = message.Replace("\r\n", "\n").Replace("\r", "\n");

        var lines = message.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var httpFirstLine = lines.First();

        if (httpFirstLine.Equals("HTTP/1.1 200 OK", StringComparison.OrdinalIgnoreCase))
            return new UpnpDiscoveryMessage(GetDiscoveryResponse(lines));

        if (httpFirstLine.Equals("NOTIFY * HTTP/1.1", StringComparison.OrdinalIgnoreCase))
            return new UpnpDiscoveryMessage(GetAdvertisementMessage(lines));

        return null;
    }

    internal static UpnpAdvertisementMessage GetAdvertisementMessage(IEnumerable<string> lines)
    {
        var dictionary = lines.Skip(1)
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .Select(l => l.Split(":", 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            .ToDictionary(split => split[0], split => split[1].Trim(), StringComparer.OrdinalIgnoreCase);

        var nts = (NotificationSubType)dictionary["NTS"];
        if (nts != NotificationSubType.ByeBye)
        {
            var server = dictionary["SERVER"];
            var upnpVersion = server.Split(' ')[1].Split('/')[1];
            return upnpVersion switch
            {
                "1.0" => GetAdvertisementMessage1_0(dictionary),
                "1.1" => GetAdvertisementMessage1_1(dictionary),
                "2.0" => GetAdvertisementMessage2_0(dictionary),
                _ => throw new NotSupportedException(),
            };
        }
        else
        {
            return GetByeByeMessage(dictionary);
        }
    }
    private static UpnpAdvertisementMessage GetAdvertisementMessage1_0(Dictionary<string, string> dictionary)
    {
        var (maxAge, received, location, nt, nts, server, usn) = GetAdvertisementMessageFields1_0(dictionary);
        return new UpnpAdvertisementMessage(maxAge, received, location, nt, nts, server, usn, null, null, null, null, null);
    }
    private static UpnpAdvertisementMessage GetAdvertisementMessage1_1(Dictionary<string, string> dictionary)
    {
        var (maxAge, received, location, nt, nts, server, usn, bootId, configId, searchPort) = GetAdvertisementMessageFields1_1(dictionary);
        return new UpnpAdvertisementMessage(maxAge, received, location, nt, nts, server, usn, bootId, configId, null, searchPort, null);
    }
    private static UpnpAdvertisementMessage GetAdvertisementMessage2_0(Dictionary<string, string> dictionary)
    {
        var (maxAge, received, location, nt, nts, server, usn, bootId, configId, nextBootId, searchPort, sLocation) = GetAdvertisementMessageFields2_0(dictionary);
        return new UpnpAdvertisementMessage(maxAge, received, location, nt, nts, server, usn, bootId, configId, nextBootId, searchPort, sLocation);
    }
    private static (TimeSpan MaxAge, DateTimeOffset Received, Uri Location, string Nt, NotificationSubType Nts, string Server, string Usn) GetAdvertisementMessageFields1_0(Dictionary<string, string> dictionary)
    {
        var cacheControl = dictionary["CACHE-CONTROL"];
        var cacheControlSplit = cacheControl?.Split("=");
        if (cacheControlSplit is null || cacheControlSplit.Length < 2)
            throw new InvalidDataException("Invalid cache control header.");
        var maxAge = TimeSpan.FromSeconds(int.Parse(cacheControlSplit[1]));
        var location = new Uri(dictionary["LOCATION"], UriKind.Absolute);
        var server = dictionary["SERVER"];
        var nt = dictionary["NT"];
        var nts = (NotificationSubType)dictionary["NTS"];
        if (!NotificationSubType.ValidNts(1, 0).Contains(nts))
            throw new InvalidDataException("Invalid notification subtype header.");
        var usn = dictionary["USN"];
        return (maxAge, DateTimeOffset.Now, location, nt, nts, server, usn);
    }
    private static (TimeSpan MaxAge, DateTimeOffset Received, Uri Location, string Nt, NotificationSubType Nts, string Server, string Usn, int BootId, int ConfigId, ushort? SearchPort) GetAdvertisementMessageFields1_1(Dictionary<string, string> dictionary)
    {
        var (maxAge, received, location, nt, nts, server, usn) = GetAdvertisementMessageFields1_0(dictionary);
        var bootId = int.Parse(dictionary["BOOTID.UPNP.ORG"]);
        var configId = int.Parse(dictionary["CONFIGID.UPNP.ORG"]);
        ushort? searchPort = dictionary.TryGetValue("SEARCHPORT.UPNP.ORG", out var sPort) ? ushort.Parse(sPort) : null;
        return (maxAge, received, location, nt, nts, server, usn, bootId, configId, searchPort);
    }
    private static (TimeSpan MaxAge, DateTimeOffset Received, Uri Location, string Nt, NotificationSubType Nts, string Server, string Usn, int BootId, int ConfigId, int? NextBootId, ushort? SearchPort, Uri? SecureLocation) GetAdvertisementMessageFields2_0(Dictionary<string, string> dictionary)
    {
        var (maxAge, received, location, nt, nts, server, usn, bootId, configId, searchPort) = GetAdvertisementMessageFields1_1(dictionary);
        int? nextBootId = nts == NotificationSubType.Update ? int.Parse(dictionary["NEXTBOOTID.UPNP.ORG"]) : null;
        var sLocation = dictionary.TryGetValue("SECURELOCATION.UPNP.ORG", out var sLoc) ? new Uri(sLoc, UriKind.Absolute) : null;
        if ("https".Equals(sLocation?.Scheme, StringComparison.InvariantCultureIgnoreCase))
            throw new InvalidDataException("Invalid scheme in secure location header.");
        return (maxAge, received, location, nt, nts, server, usn, bootId, configId, nextBootId, searchPort, sLocation);
    }

    private static UpnpAdvertisementMessage GetByeByeMessage(Dictionary<string, string> dictionary)
    {
        var nt = dictionary["NT"];
        var usn = dictionary["USN"];
        int? bootId = null;
        if (dictionary.TryGetValue("BOOTID.UPNP.ORG", out var bId))
            bootId = int.Parse(bId);
        int? configId = null;
        if (dictionary.TryGetValue("CONFIGID.UPNP.ORG", out var cId))
            configId = int.Parse(cId);
        return new UpnpAdvertisementMessage(null, DateTimeOffset.Now, null, nt, NotificationSubType.ByeBye, null, usn, bootId, configId, null, null, null);
    }

    internal static UpnpDiscoveryResponse GetDiscoveryResponse(IEnumerable<string> lines)
    {
        var dictionary = lines.Skip(1)
            .Where(l => !string.IsNullOrWhiteSpace(l))
            .Select(l => l.Split(":", 2, StringSplitOptions.TrimEntries))
            .ToDictionary(split => split[0], split => split[1].Trim(), StringComparer.OrdinalIgnoreCase);

        var server = dictionary["SERVER"];

        var upnpVersion = server.Split(' ')[1].Split('/')[1];
        return upnpVersion switch
        {
            "1.0" => GetDiscoveryResponse1_0(dictionary),
            "1.1" => GetDiscoveryResponse1_1(dictionary),
            "2.0" => GetDiscoveryResponse2_0(dictionary),
            _ => throw new NotSupportedException(),
        };
    }
    private static UpnpDiscoveryResponse GetDiscoveryResponse1_0(Dictionary<string, string> dictionary)
    {
        var (MaxAge, Date, Location, Server, SearchTarget, Usn) = GetDiscoveryResponseFields1_0(dictionary);
        return new UpnpDiscoveryResponse(MaxAge, Date, Location, Server, SearchTarget, Usn, null, null, null, null);
    }
    private static UpnpDiscoveryResponse GetDiscoveryResponse1_1(Dictionary<string, string> dictionary)
    {
        var (MaxAge, Date, Location, Server, SearchTarget, Usn, BootId, ConfigId, SearchPort) = GetDiscoveryResponseFields1_1(dictionary);
        return new UpnpDiscoveryResponse(MaxAge, Date, Location, Server, SearchTarget, Usn, null, BootId, ConfigId, SearchPort);
    }
    private static UpnpDiscoveryResponse GetDiscoveryResponse2_0(Dictionary<string, string> dictionary)
    {
        var (MaxAge, Date, Location, Server, SearchTarget, Usn, BootId, ConfigId, SearchPort, SecureLocation) = GetDiscoveryResponseFields2_0(dictionary);
        return new UpnpDiscoveryResponse(MaxAge, Date, Location, Server, SearchTarget, Usn, SecureLocation, BootId, ConfigId, SearchPort);
    }
    private static (TimeSpan MaxAge, DateTimeOffset Date, Uri Location, string Server, string SearchTarget, string Usn) GetDiscoveryResponseFields1_0(Dictionary<string, string> dictionary)
    {
        var cacheControl = dictionary["CACHE-CONTROL"];
        var cacheControlSplit = cacheControl?.Split("=");
        if (cacheControlSplit is null || cacheControlSplit.Length < 2)
            throw new InvalidDataException();
        var maxAge = TimeSpan.FromSeconds(int.Parse(cacheControlSplit[1]));
        var date = dictionary.TryGetValue("DATE", out var dt) ? DateTimeOffset.Parse(dt) : DateTimeOffset.Now;
        _ = dictionary["EXT"];
        var location = new Uri(dictionary["LOCATION"], UriKind.Absolute);
        var server = dictionary["SERVER"];
        var st = dictionary["ST"];
        var usn = dictionary["USN"];
        return (maxAge, date, location, server, st, usn);
    }
    private static (TimeSpan MaxAge, DateTimeOffset Date, Uri Location, string Server, string SearchTarget, string Usn, int BootId, int? ConfigId, ushort? SearchPort) GetDiscoveryResponseFields1_1(Dictionary<string, string> dictionary)
    {
        (TimeSpan maxAge, DateTimeOffset date, Uri location, string server, string st, string usn) = GetDiscoveryResponseFields1_0(dictionary);
        var bootId = int.Parse(dictionary["BOOTID.UPNP.ORG"]);
        int? configId = dictionary.TryGetValue("CONFIGID.UPNP.ORG", out var cId) ? int.Parse(cId) : null;
        ushort? searchPort = dictionary.TryGetValue("SEARCHPORT.UPNP.ORG", out var sPort) ? ushort.Parse(sPort) : null;
        return (maxAge, date, location, server, st, usn, bootId, configId, searchPort);
    }
    private static (TimeSpan MaxAge, DateTimeOffset Date, Uri Location, string Server, string SearchTarget, string Usn, int BootId, int? ConfigId, ushort? SearchPort, Uri? SecureLocation) GetDiscoveryResponseFields2_0(Dictionary<string, string> dictionary)
    {
        (TimeSpan maxAge, DateTimeOffset date, Uri location, string server, string st, string usn, int bootId, int? configId, ushort? searchPort) = GetDiscoveryResponseFields1_1(dictionary);
        var sLocation = dictionary.TryGetValue("SECURELOCATION.UPNP.ORG", out var sLoc) ? new Uri(sLoc, UriKind.Absolute) : null;
        if (sLocation is not null && sLocation.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException();
        return (maxAge, date, location, server, st, usn, bootId, configId, searchPort, sLocation);
    }
}
