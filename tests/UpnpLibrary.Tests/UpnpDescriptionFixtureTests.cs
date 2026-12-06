using System.Net.Mime;
using System.Xml;
using System.Xml.Linq;
using UpnpLibrary.Uda.Common;

namespace UpnpLibrary.Tests;

/// <summary>
/// Parses real-world device description documents (from async_upnp_client, MIT)
/// and checks the library's <see cref="UpnpDescription.Parse"/> against them.
/// </summary>
public class UpnpDescriptionFixtureTests
{
    private static UpnpDescription Parse(string relativePath)
    {
        XElement element = XElement.Parse(FixtureHelper.Read(relativePath));
        return UpnpDescription.Parse(element, "http://192.168.1.1:80/");
    }

    [Fact]
    public void Dmr_Device_Parses_Full_Structure()
    {
        UpnpDescription description = Parse("description/device_dmr.xml");

        Assert.Equal(1, description.SpecVersion.Major);
        Assert.Equal(0, description.SpecVersion.Minor);
        Assert.Equal("urn:schemas-upnp-org:device:MediaRenderer:1", description.RootDevice.DeviceType.ToString());
        Assert.Equal("Dummy TV", description.RootDevice.FriendlyName);
        Assert.Equal("Steven", description.RootDevice.Manufacturer);
        Assert.Equal("uuid:00000000-0000-0000-0000-000000000000", description.RootDevice.UniqueDeviceName.ToString());
        Assert.True(description.RootDevice.IsRootDevice);

        UpnpIcon[] icons = Assert.NotNull(description.RootDevice.IconList).ToArray();
        UpnpIcon icon = icons[0];
        Assert.Equal(MediaTypeNames.Image.Jpeg, icon.MimeType);
        Assert.Equal(48, icon.Width);
        Assert.Equal(48, icon.Height);
        Assert.Equal(24, icon.ColorDepth);
        // The relative icon URL is resolved against the description's base URL.
        Assert.Equal(new Uri("http://192.168.1.1/device_icon_48.jpg"), icon.Url);
        Assert.Equal(4, icons.Length);

        UpnpService[] services = Assert.NotNull(description.RootDevice.ServiceList).ToArray();
        Assert.Equal(3, services.Length);
        Assert.Equal("urn:schemas-upnp-org:service:RenderingControl:1", services[0].ServiceType.ToString());
        Assert.Equal("urn:upnp-org:serviceId:RenderingControl", services[0].ServiceId);
        Assert.Equal(new Uri("http://192.168.1.1:80/RenderingControl_1.xml"), services[0].ScpdUrl);
        Assert.Equal(new Uri("http://192.168.1.1:80/upnp/control/RenderingControl1"), services[0].ControlUrl);
        Assert.Equal(new Uri("http://192.168.1.1:80/upnp/event/RenderingControl1"), services[0].EventSubUrl);
        Assert.Equal("urn:schemas-upnp-org:service:ConnectionManager:1", services[1].ServiceType.ToString());
        Assert.Equal("urn:schemas-upnp-org:service:AVTransport:1", services[2].ServiceType.ToString());
    }

    [Fact]
    public void Dms_Device_Parses()
    {
        UpnpDescription description = Parse("description/device_dms.xml");

        Assert.Equal("urn:schemas-upnp-org:device:MediaServer:1", description.RootDevice.DeviceType.ToString());
        Assert.Equal("uuid:11111111-0000-0000-0000-000000000000", description.RootDevice.UniqueDeviceName.ToString());
        UpnpService[] services = Assert.NotNull(description.RootDevice.ServiceList).ToArray();
        Assert.Equal(2, services.Length);
        Assert.Equal("urn:schemas-upnp-org:service:ContentDirectory:1", services[0].ServiceType.ToString());
        Assert.Equal("urn:schemas-upnp-org:service:ConnectionManager:1", services[1].ServiceType.ToString());
    }

    [Fact]
    public void Igd_Device_Parses()
    {
        UpnpDescription description = Parse("description/device_igd.xml");

        Assert.Equal("urn:schemas-upnp-org:device:InternetGatewayDevice:1", description.RootDevice.DeviceType.ToString());
        UpnpService[] services = Assert.NotNull(description.RootDevice.ServiceList).ToArray();
        Assert.Single(services);
        Assert.Equal("urn:schemas-upnp-org:service:Layer3Forwarding:1", services[0].ServiceType.ToString());

        // The WAN services live on nested devices.
        UpnpDevice wanDevice = Assert.NotNull(description.RootDevice.DeviceList)[0];
        Assert.Equal("urn:schemas-upnp-org:device:WANDevice:1", wanDevice.DeviceType.ToString());
        UpnpDevice wanConnDevice = Assert.NotNull(wanDevice.DeviceList)[0];
        Assert.Equal("urn:schemas-upnp-org:device:WANConnectionDevice:1", wanConnDevice.DeviceType.ToString());
        UpnpService wanIpService = Assert.NotNull(wanConnDevice.ServiceList)[0];
        Assert.Equal("urn:schemas-upnp-org:service:WANIPConnection:1", wanIpService.ServiceType.ToString());
    }

    [Fact]
    public void OpenHome_Media_Device_Parses()
    {
        UpnpDescription description = Parse("description/device_ohmedia.xml");

        // Non-upnp-org vendor domain, 6 services.
        Assert.Equal("urn:linn-co-uk:device:Source:1", description.RootDevice.DeviceType.ToString());
        Assert.Equal("uuid:dummy_device_udn", description.RootDevice.UniqueDeviceName.ToString());
        UpnpService[] services = Assert.NotNull(description.RootDevice.ServiceList).ToArray();
        Assert.Equal(6, services.Length);
        Assert.Equal("urn:av-openhome-org:service:Volume:4", services[2].ServiceType.ToString());
    }

    [Fact]
    public void Simple_Server_Device_Parses()
    {
        UpnpDescription description = Parse("description/device_server.xml");

        Assert.Equal("urn:schemas-upnp-org:device:TestServerDevice:1", description.RootDevice.DeviceType.ToString());
        UpnpService[] services = Assert.NotNull(description.RootDevice.ServiceList).ToArray();
        Assert.Single(services);
        Assert.Equal("urn:schemas-upnp-org:service:TestServerService:1", services[0].ServiceType.ToString());
    }

    [Fact]
    public void Embedded_Device_With_Legacy_Type_Parses()
    {
        // Real devices frequently use the legacy two-part device type "RootDevice:1".
        UpnpDescription description = Parse("description/device_embedded.xml");

        UpnpType type = description.RootDevice.DeviceType;
        Assert.True(type.IsDevice);
        Assert.Equal("RootDevice", type.Type);
        Assert.Equal(1, type.Version);

        // The root device carries no services; they live on the embedded device.
        Assert.Empty(description.RootDevice.ServiceList ?? []);
        UpnpDevice embedded = Assert.NotNull(description.RootDevice.DeviceList)[0];
        Assert.Equal("urn:schemas-upnp-org:device:MediaRenderer:1", embedded.DeviceType.ToString());
        Assert.Equal(3, Assert.NotNull(embedded.ServiceList).Length);
    }

    [Fact]
    public void Bad_Namespace_Device_Is_Accepted()
    {
        // The library is namespace-agnostic (it follows the root's default namespace),
        // so a made-up root namespace is accepted.
        UpnpDescription description = Parse("description/device_bad_namespace.xml");

        Assert.Equal(3, Assert.NotNull(description.RootDevice.ServiceList).Length);
    }

    [Fact]
    public void Incomplete_Device_Parses_With_Empty_Service_List()
    {
        UpnpDescription description = Parse("description/device_incomplete.xml");

        Assert.Empty(description.RootDevice.ServiceList ?? []);
    }

    [Fact]
    public void Device_With_Empty_Scpd_Parses()
    {
        // The description itself is valid; the pointed-to SCPD is empty (see descriptor_empty.xml).
        UpnpDescription description = Parse("description/device_with_empty_descriptor.xml");

        UpnpService[] services = Assert.NotNull(description.RootDevice.ServiceList).ToArray();
        Assert.Equal(4, services.Length);
        Assert.Equal("urn:schemas-tencent-com:service:QPlay:1", services[3].ServiceType.ToString());
    }

    [Fact]
    public void Empty_Descriptor_File_Does_Not_Parse()
    {
        Assert.Throws<XmlException>(() => XElement.Parse(FixtureHelper.Read("description/descriptor_empty.xml")));
    }
}
