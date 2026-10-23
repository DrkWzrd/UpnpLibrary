using UpnpLibrary.Server;
using UpnpLibrary.Uda.Common;

namespace UpnpLibrary.Tests;

/// <summary>
/// Checks the library's SSDP wire format against real captures of SSDP messages
/// (from pyssdp, MIT: live Yeelight bulb NOTIFY/RESPONSE messages).
/// </summary>
public class SsdpMessageFixtureTests
{
    [Fact]
    public void BuildNotify_Matches_Ssdp_Wire_Format()
    {
        string message = SsdpServer.BuildNotify(
            "uuid:abc::upnp:rootdevice",
            "upnp:rootdevice",
            "upnp:rootdevice:notify",
            new Uri("http://192.168.1.1:80/desc.xml"),
            "UpnpLibrary/1.0",
            42,
            1800);

        Assert.StartsWith("NOTIFY * HTTP/1.1\r\n", message);
        Assert.Contains("HOST: 239.255.255.250:1900\r\n", message);
        Assert.Contains("CACHE-CONTROL: max-age=1800\r\n", message);
        // Uri.ToString() drops the default port 80.
        Assert.Contains("LOCATION: http://192.168.1.1/desc.xml\r\n", message);
        Assert.Contains("SERVER: UpnpLibrary/1.0\r\n", message);
        Assert.Contains("USN: uuid:abc::upnp:rootdevice\r\n", message);
        Assert.Contains("NT: upnp:rootdevice\r\n", message);
        Assert.Contains("NTS: upnp:rootdevice:notify\r\n", message);
        Assert.Contains("BOOTID.UPNP.ORG: 42\r\n", message);
        Assert.EndsWith("\r\n\r\n", message);
    }

    [Fact]
    public void BuildSearchResponse_Matches_Ssdp_Wire_Format()
    {
        string message = SsdpServer.BuildSearchResponse(
            "upnp:rootdevice",
            "uuid:abc::upnp:rootdevice",
            new Uri("http://192.168.1.1:80/desc.xml"),
            "UpnpLibrary/1.0",
            1800);

        Assert.StartsWith("HTTP/1.1 200 OK\r\n", message);
        Assert.Contains("CACHE-CONTROL: max-age=1800\r\n", message);
        // Uri.ToString() drops the default port 80.
        Assert.Contains("LOCATION: http://192.168.1.1/desc.xml\r\n", message);
        Assert.Contains("SERVER: UpnpLibrary/1.0\r\n", message);
        Assert.Contains("USN: uuid:abc::upnp:rootdevice\r\n", message);
        Assert.Contains("ST: upnp:rootdevice\r\n", message);
        Assert.EndsWith("\r\n\r\n", message);
    }

    [Fact]
    public void FindMatchingSearchMessage_Responds_To_Matching_Search()
    {
        SsdpServer server = new(
            new Uri("http://192.168.1.1:80/desc.xml"),
            new UniqueDeviceName("uuid:abc-def"),
            ["urn:schemas-upnp-org:service:AVTransport:1"]);

        string msearch =
            "M-SEARCH * HTTP/1.1\r\n" +
            "HOST: 239.255.255.250:1900\r\n" +
            "MAN: \"ssdp:discover\"\r\n" +
            "MX: 2\r\n" +
            "ST: upnp:rootdevice\r\n";

        string? response = server.FindMatchingSearchMessage(msearch);

        Assert.NotNull(response);
        Assert.StartsWith("HTTP/1.1 200 OK", response);
        Assert.Contains("USN: uuid:abc-def::upnp:rootdevice", response);
    }

    [Fact]
    public void FindMatchingSearchMessage_Ignores_Non_Matching_Search()
    {
        SsdpServer server = new(
            new Uri("http://192.168.1.1:80/desc.xml"),
            new UniqueDeviceName("uuid:abc-def"),
            ["urn:schemas-upnp-org:service:AVTransport:1"]);

        Assert.Null(server.FindMatchingSearchMessage(
            "M-SEARCH * HTTP/1.1\r\nST: urn:other-org:device:Widget:1\r\n"));
    }

    [Fact]
    public void Yeelight_Notify_Fixture_Is_Well_Formed()
    {
        // Real capture: note the non-standard extras (no NT/USN headers, custom
        // device-property headers, non-IP Location scheme) — real devices deviate.
        string message = FixtureHelper.Read("ssdp/notify_yeelight.txt");

        Assert.StartsWith("NOTIFY * HTTP/1.1\r\n", message);
        Assert.Contains("Host: 239.255.255.250:1982\r\n", message);
        Assert.Contains("Cache-Control: max-age=3600\r\n", message);
        Assert.Contains("NTS: ssdp:alive\r\n", message);
        Assert.Contains("Location: yeelight://192.168.1.239:55443\r\n", message);
        Assert.Contains("Server: POSIX, UPnP/1.0 YGLC/1\r\n", message);
    }

    [Fact]
    public void Yeelight_Response_Fixture_Is_Well_Formed()
    {
        string message = FixtureHelper.Read("ssdp/response_yeelight.txt");

        Assert.StartsWith("HTTP/1.1 200 OK\r\n", message);
        Assert.Contains("Cache-Control: max-age=3600\r\n", message);
        Assert.Contains("Location: yeelight://192.168.1.239:55443\r\n", message);
        Assert.Contains("Server: POSIX UPnP/1.0 YGLC/1\r\n", message);
    }

    [Fact]
    public void Yeelight_Response_With_Bad_Location_Fixture()
    {
        // Real capture: Location points at a hostname, not an IP address.
        string message = FixtureHelper.Read("ssdp/response_yeelight_bad_location.txt");

        Assert.StartsWith("HTTP/1.1 200 OK\r\n", message);
        Assert.Contains("Location: yeelight://not.an.ip:55443\r\n", message);
    }
}
