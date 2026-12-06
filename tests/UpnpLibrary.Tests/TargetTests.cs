using UpnpLibrary.Uda.Common;
using Xunit;

namespace UpnpLibrary.Tests;

public class TargetTests
{
    [Fact]
    public void RootDevice_Parses()
    {
        Target t = "upnp:rootdevice";
        Assert.True(t.IsUpnpRootDevice);
        Assert.True(t.IsDevice);
        Assert.False(t.IsService);
    }

    [Fact]
    public void SsdpAll_Parses()
    {
        Target t = "ssdp:all";
        Assert.False(t.IsDevice);
        Assert.False(t.IsService);
        Assert.Null(t.Uuid);
    }

    [Fact]
    public void Uuid_Parses()
    {
        Target t = "uuid:1234-5678-abcd";
        Assert.True(t.IsDevice);
        Assert.NotNull(t.Uuid);
    }

    [Fact]
    public void DeviceUrn_Parses()
    {
        Target t = "urn:upnp-org:device:RootDevice:1";
        Assert.True(t.IsDevice);
        Assert.False(t.IsService);
        Assert.NotNull(t.Type);
    }

    [Fact]
    public void ServiceUrn_Parses()
    {
        Target t = "urn:upnp-org:service:Power:1";
        Assert.False(t.IsDevice);
        Assert.True(t.IsService);
        Assert.NotNull(t.Type);
    }

    [Fact]
    public void Invalid_Throws()
    {
        Assert.Throws<InvalidDataException>(() => new Target("nonsense"));
    }

    [Fact]
    public void Parsing_IsCaseInsensitive()
    {
        Target t = "UPNP:ROOTDEVICE";
        Assert.True(t.IsUpnpRootDevice);
        Assert.True(t.IsDevice);
        Assert.False(t.IsService);
    }
}

public class UniqueNameTests
{
    [Fact]
    public void UniqueDeviceName_ParsesUuid()
    {
        Assert.True(UniqueDeviceName.TryParse("uuid:1234-5678", out UniqueDeviceName? udn));
        Assert.NotNull(udn);
        Assert.Equal("1234-5678", udn.Uuid);
    }

    [Fact]
    public void UniqueDeviceName_RejectsNonUuid()
    {
        Assert.False(UniqueDeviceName.TryParse("urn:upnp-org:service:Power:1", out _));
    }

    [Fact]
    public void UniqueServiceName_ParsesUuid()
    {
        UniqueServiceName usn = "uuid:1234-5678::upnp:rootdevice";
        Assert.Equal("1234-5678", usn.DeviceUuid.Uuid);
        Assert.True(usn.IsRootDevice);
    }

    [Fact]
    public void UniqueServiceName_RejectsGarbage()
    {
        Assert.Throws<InvalidDataException>(() => _ = new UniqueServiceName("garbage"));
    }
}
