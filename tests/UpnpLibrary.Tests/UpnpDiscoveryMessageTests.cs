using System.Net;
using System.Net.Sockets;
using System.Text;
using UpnpLibrary.Uda;
using UpnpLibrary.Uda.Common;
using UpnpLibrary.Uda.Common.Discovery;
using Xunit;

namespace UpnpLibrary.Tests;

public class UpnpDiscoveryMessageTests
{
    private const string Advertisement = """
        NOTIFY * HTTP/1.1
        HOST: 239.255.255.250:1900
        CACHE-CONTROL: max-age=1800
        LOCATION: http://192.168.0.10:80/desc.xml
        NT: upnp:rootdevice
        NTS: uuid:1234-5678:notify
        SERVER: TestServer/1.1 UPnP/1.1
        USN: uuid:1234-5678::upnp:rootdevice
        BOOTID.UPNP.ORG: 7
        """;

    private const string SearchResponse = """
        HTTP/1.1 200 OK
        CACHE-CONTROL: max-age=120
        LOCATION: http://192.168.0.10:80/desc.xml
        ST: upnp:rootdevice
        USN: uuid:1234-5678::upnp:rootdevice
        SERVER: TestServer/1.0
        DATE: Wed, 22 Oct 2025 10:00:00 GMT
        """;

    private static UpnpDiscoveryMessage? Parse(string raw)
        => Utils.ProcessUdpReceiveResult(new UdpReceiveResult(
            Encoding.UTF8.GetBytes(raw),
            new IPEndPoint(IPAddress.Parse("192.168.0.10"), 1900)));

    [Fact]
    public void Parse_Advertisement()
    {
        UpnpDiscoveryMessage? msg = Parse(Advertisement);
        Assert.NotNull(msg);

        Assert.True(msg.IsAdvertisement);
        Assert.Null(msg.Response);
        Assert.NotNull(msg.Advertisement);
        Assert.Equal(7, msg.BootId);
        Assert.Equal(TimeSpan.FromSeconds(1800), msg.CacheControlMaxAge);
        Assert.Equal("TestServer/1.1 UPnP/1.1", msg.Server);
        Assert.Equal(new Uri("http://192.168.0.10:80/desc.xml"), msg.Location);
        Assert.Equal("1234-5678", msg.UniqueServiceName.DeviceUuid.Uuid);
        Assert.Equal(new Target("upnp:rootdevice"), msg.Target);
    }

    [Fact]
    public void Parse_SearchResponse()
    {
        UpnpDiscoveryMessage? msg = Parse(SearchResponse);
        Assert.NotNull(msg);

        Assert.False(msg.IsAdvertisement);
        Assert.Null(msg.Advertisement);
        Assert.NotNull(msg.Response);
        Assert.Equal(new Target("upnp:rootdevice"), msg.Target);
        Assert.Equal("1234-5678", msg.UniqueServiceName.DeviceUuid.Uuid);
    }

    [Fact]
    public void Parse_Garbage_ReturnsNull()
    {
        Assert.Null(Parse("this is not ssdp"));
    }

    [Fact]
    public void Parse_EmptyBuffer_ReturnsNull()
    {
        Assert.Null(Parse(string.Empty));
    }
}
