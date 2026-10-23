using System.Collections.Immutable;
using System.Xml.Linq;
using UpnpLibrary.Uda.Common;
using Xunit;

namespace UpnpLibrary.Tests;

public class UpnpDescriptionTests
{
    // Two children: the service lives under the SECOND one, so the tree
    // search must keep looking past the first branch.
    private const string DescriptionXml = """
        <root xmlns="urn:schemas-upnp-org:device-1-0">
          <specVersion><major>1</major><minor>0</minor></specVersion>
          <device>
            <deviceType>urn:upnp-org:device:root:1</deviceType>
            <friendlyName>Test Root</friendlyName>
            <manufacturer>Test</manufacturer>
            <modelName>Test</modelName>
            <UDN>uuid:root-udn</UDN>
            <serviceList>
              <service>
                <serviceType>urn:upnp-org:service:Power:1</serviceType>
                <serviceId>uuid:root-udn::urn:upnp-org:serviceId:Power</serviceId>
                <SCPDURL>/power.xml</SCPDURL>
                <controlURL>/power</controlURL>
                <eventSubURL>/power</eventSubURL>
              </service>
            </serviceList>
            <deviceList>
              <device>
                <deviceType>urn:upnp-org:device:Zone:1</deviceType>
                <friendlyName>Zone A</friendlyName>
                <manufacturer>Test</manufacturer>
                <modelName>Zone</modelName>
                <UDN>uuid:zone-a</UDN>
              </device>
              <device>
                <deviceType>urn:upnp-org:device:Zone:1</deviceType>
                <friendlyName>Zone B</friendlyName>
                <manufacturer>Test</manufacturer>
                <modelName>Zone</modelName>
                <UDN>uuid:zone-b</UDN>
                <serviceList>
                  <service>
                    <serviceType>urn:upnp-org:service:Zone:1</serviceType>
                    <serviceId>uuid:zone-b::urn:upnp-org:serviceId:Zone</serviceId>
                    <SCPDURL>/zone.xml</SCPDURL>
                    <controlURL>/zone</controlURL>
                    <eventSubURL>/zone</eventSubURL>
                  </service>
                </serviceList>
              </device>
            </deviceList>
          </device>
        </root>
        """;

    private static UpnpDescription Parse()
        => UpnpDescription.Parse(XElement.Parse(DescriptionXml), "http://192.168.0.10:80/");

    [Fact]
    public void Parse_ExtractsRootDevice()
    {
        UpnpDescription desc = Parse();
        Assert.Equal("Test Root", desc.RootDevice.FriendlyName);
        Assert.Equal("root-udn", desc.RootDevice.UniqueDeviceName.Uuid);
        Assert.Equal("uuid:root-udn", desc.RootDevice.UniqueDeviceName.ToString());
        Assert.Equal(new SpecVersion(1, 0), desc.SpecVersion);
    }

    [Fact]
    public void Parse_ResolvesRelativeUrls()
    {
        UpnpDescription desc = Parse();
        var services = desc.RootDevice.ServiceList ?? ImmutableArray<UpnpService>.Empty;
        UpnpService svc = services.AsSpan()[0];
        Assert.Equal(new Uri("http://192.168.0.10:80/power.xml"), svc.ScpdUrl);
        Assert.Equal(new Uri("http://192.168.0.10:80/power"), svc.ControlUrl);
    }

    [Fact]
    public void FindDevice_FindsNestedChild()
    {
        UpnpDescription desc = Parse();
        UpnpDevice? found = desc.RootDevice.FindDevice(new UniqueDeviceName("uuid:zone-b"));
        Assert.NotNull(found);
        Assert.Equal("Zone B", found!.FriendlyName);
    }

    [Fact]
    public void FindDevice_ReturnsNullWhenMissing()
    {
        UpnpDescription desc = Parse();
        Assert.Null(desc.RootDevice.FindDevice(new UniqueDeviceName("uuid:unknown")));
    }

    [Fact]
    public void FindService_FindsServiceUnderSecondChild()
    {
        UpnpDescription desc = Parse();
        UpnpService? found = desc.RootDevice.FindService(new Target("urn:upnp-org:service:Zone:1"));
        Assert.NotNull(found);
        Assert.Equal("uuid:zone-b::urn:upnp-org:serviceId:Zone", found!.ServiceId);
    }

    [Fact]
    public void FindService_FindsRootService()
    {
        UpnpDescription desc = Parse();
        UpnpService? found = desc.RootDevice.FindService(new Target("urn:upnp-org:service:Power:1"));
        Assert.NotNull(found);
    }

    [Fact]
    public void FindService_ByUuid()
    {
        UpnpDescription desc = Parse();
        UpnpService? found = desc.RootDevice.FindService(new UniqueServiceName("uuid:zone-b::urn:upnp-org:service:Zone:1"));
        Assert.NotNull(found);
    }

    [Fact]
    public void FindService_ReturnsNullWhenMissing()
    {
        UpnpDescription desc = Parse();
        Assert.Null(desc.RootDevice.FindService(new Target("urn:upnp-org:service:Unknown:9")));
    }

    [Fact]
    public void FindService_WithDeviceTarget_Throws()
    {
        UpnpDescription desc = Parse();
        Assert.Throws<ArgumentException>(() => desc.RootDevice.FindService(new Target("upnp:rootdevice")));
    }
}
