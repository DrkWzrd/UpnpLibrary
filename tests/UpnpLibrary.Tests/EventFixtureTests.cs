using System.Xml.Linq;
using UpnpLibrary.Server;
using Xunit;

namespace UpnpLibrary.Tests;

/// <summary>
/// Checks the library's event notification bodies against real-world propertyset
/// documents (from async_upnp_client, MIT).
/// </summary>
public class EventFixtureTests
{
    [Fact]
    public void BuildEventBody_Matches_Uda_Event_Format()
    {
        string body = UpnpEventServer.BuildEventBody(new Dictionary<string, string>
        {
            ["Volume"] = "42",
            ["Mute"] = "1",
        });

        XElement root = XElement.Parse(body);
        Assert.Equal("propertyset", root.Name.LocalName);
        Assert.Equal("urn:schemas-upnp-org:event-1-0", root.Name.NamespaceName);

        XElement first = root.Elements().First();
        Assert.Equal("event", first.Name.LocalName);
        Assert.Equal("42", first.Elements().First(e => e.Name.LocalName == "val").Value);
        Assert.Equal("Volume", first.Elements().First(e => e.Name.LocalName == "propname").Value);
    }

    [Fact]
    public void BuildEventBody_Escapes_Xml_Special_Characters()
    {
        string body = UpnpEventServer.BuildEventBody(new Dictionary<string, string>
        {
            ["A&B"] = "<x>",
        });

        Assert.Contains("<E:val>&lt;x&gt;</E:val>", body);
        Assert.Contains("<E:propname>A&amp;B</E:propname>", body);
    }

    [Fact]
    public void Dlna_Propertyset_Fixture_Is_Well_Formed()
    {
        // Real-world NOTIFY propertyset (DLNA/OpenHome style: <property> with named
        // state variables, no <event>/<val> wrapper).
        XElement root = XElement.Parse(FixtureHelper.Read("event/notify_Volume.xml"));

        Assert.Equal("propertyset", root.Name.LocalName);
        Assert.Equal("urn:schemas-upnp-org:event-1-0", root.Name.NamespaceName);

        XElement property = root.Elements().First();
        Assert.Equal("property", property.Name.LocalName);
        Assert.Equal("42", property.Elements().First(e => e.Name.LocalName == "Volume").Value);
    }

    [Fact]
    public void Mute_Propertyset_Fixture_Is_Well_Formed()
    {
        XElement root = XElement.Parse(FixtureHelper.Read("event/notify_Mute.xml"));

        XElement property = root.Elements().First();
        Assert.Equal("1", property.Elements().First(e => e.Name.LocalName == "Mute").Value);
    }
}
