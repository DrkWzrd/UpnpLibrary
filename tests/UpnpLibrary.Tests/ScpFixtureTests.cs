using System.Xml.Linq;
using UpnpLibrary.Uda.Common.SCP;
using Xunit;

namespace UpnpLibrary.Tests;

/// <summary>
/// Parses real-world SCPD documents (from async_upnp_client, MIT) and checks the
/// library's <see cref="ServiceControlPointDefinition.Parse"/> against them.
/// </summary>
public class ScpFixtureTests
{
    private static ServiceControlPointDefinition Parse(string relativePath)
    {
        XElement element = XElement.Parse(FixtureHelper.Read(relativePath));
        return ServiceControlPointDefinition.Parse(element);
    }

    [Fact]
    public void AvTransport_Scpd_Parses()
    {
        ServiceControlPointDefinition definition = Parse("scpd/AVTransport_1.xml");

        Assert.Equal(1, definition.SpecVersion.Major);
        Assert.Equal(0, definition.SpecVersion.Minor);
        ScpAction[] actions = Assert.NotNull(definition.ActionList).ToArray();
        Assert.Contains(actions, a => a.Name == "Play");
        Assert.Contains(actions, a => a.Name == "Stop");
        Assert.Contains(actions, a => a.Name == "GetPositionInfo");
        Assert.Contains(definition.ServiceStateTable, v => v.Name == "TransportState" && v.DataType == "string");
        Assert.Contains(definition.ServiceStateTable, v => v.Name == "A_ARG_TYPE_InstanceID" && v.DataType == "ui4");
    }

    [Fact]
    public void WanIpConnection_Scpd_Parses()
    {
        ServiceControlPointDefinition definition = Parse("scpd/WANIPConnection.xml");

        ScpAction[] actions = Assert.NotNull(definition.ActionList).ToArray();
        Assert.Contains(actions, a => a.Name == "SetConnectionType");
        Assert.Contains(actions, a => a.Name == "GetStatusInfo");
        Assert.Contains(actions, a => a.Name == "AddPortMapping");
        Assert.Contains(actions, a => a.Name == "DeletePortMapping");
        Assert.Contains(definition.ServiceStateTable, v => v.Name == "ConnectionStatus" && v.DataType == "string");
    }

    [Fact]
    public void ContentDirectory_Scpd_Parses()
    {
        ServiceControlPointDefinition definition = Parse("scpd/ContentDirectory_1.xml");

        ScpAction[] actions = Assert.NotNull(definition.ActionList).ToArray();
        Assert.Contains(actions, a => a.Name == "Browse");
        Assert.Contains(actions, a => a.Name == "GetSystemUpdateID");
    }

    [Fact]
    public void I8_Scpd_Parses()
    {
        ServiceControlPointDefinition definition = Parse("scpd/scpd_i8.xml");

        ScpAction action = Assert.NotNull(definition.ActionList)[0];
        Assert.Equal("X_BigIntegers", action.Name);
        ScpActionArgument[] arguments = Assert.NotNull(action.ArgumentList).ToArray();
        Assert.Equal(2, arguments.Length);
        Assert.Contains(arguments, a => a.Name == "SignedEight" && a.Direction == ScpActionArgumentDirection.In && a.RelatedStateVariable == "A_ARG_TYPE_I");
        Assert.Contains(arguments, a => a.Name == "UnsignedEight" && a.Direction == ScpActionArgumentDirection.In && a.RelatedStateVariable == "A_ARG_TYPE_UI");

        Assert.Equal(2, definition.ServiceStateTable.Length);
        Assert.Contains(definition.ServiceStateTable, v => v.Name == "A_ARG_TYPE_I" && v.DataType == "i8" && !v.SendEvents);
        Assert.Contains(definition.ServiceStateTable, v => v.Name == "A_ARG_TYPE_UI" && v.DataType == "ui8" && !v.SendEvents);
    }

    [Fact]
    public void RenderingControl_Scpd_Parses()
    {
        ServiceControlPointDefinition definition = Parse("scpd/RenderingControl_1.xml");

        ScpAction[] actions = Assert.NotNull(definition.ActionList).ToArray();
        Assert.Equal(4, actions.Length);

        ScpAction getMute = actions.First(a => a.Name == "GetMute");
        ScpActionArgument[] arguments = Assert.NotNull(getMute.ArgumentList).ToArray();
        Assert.Equal(3, arguments.Length);
        ScpActionArgument currentMute = arguments.First(a => a.Name == "CurrentMute");
        Assert.Equal(ScpActionArgumentDirection.Out, currentMute.Direction);
        Assert.Equal("Mute", currentMute.RelatedStateVariable);

        ScpStateVariable volume = definition.ServiceStateTable.First(v => v.Name == "Volume");
        Assert.Equal("ui2", volume.DataType);
        AllowedValueRange range = Assert.NotNull(volume.AllowedValueRange);
        Assert.Equal(0, range.Minimum);
        Assert.Equal(100, range.Maximum);
        Assert.Equal(1, range.Step);

        ScpStateVariable channel = definition.ServiceStateTable.First(v => v.Name == "A_ARG_TYPE_Channel");
        Assert.Equal(["Master"], channel.AllowedValues);
        Assert.False(channel.SendEvents);

        // The fixture uses the legacy <sendEventsAttribute>no</sendEventsAttribute> child for
        // A_ARG_TYPE_InstanceID; the library only reads the sendEvents attribute, so it
        // defaults to true. Documented leniency.
        ScpStateVariable instanceId = definition.ServiceStateTable.First(v => v.Name == "A_ARG_TYPE_InstanceID");
        Assert.True(instanceId.SendEvents);
    }

    [Fact]
    public void Bad_Root_Tag_Scpd_Is_Accepted()
    {
        // The library does not validate the root element name.
        ServiceControlPointDefinition definition = Parse("scpd/RenderingControl_1_bad_root_tag.xml");

        Assert.Equal(4, Assert.NotNull(definition.ActionList).Length);
        Assert.Equal(7, definition.ServiceStateTable.Length);
    }

    [Fact]
    public void Bad_Namespace_Scpd_Is_Accepted()
    {
        // The library is namespace-agnostic.
        ServiceControlPointDefinition definition = Parse("scpd/RenderingControl_1_bad_namespace.xml");

        Assert.Equal(4, Assert.NotNull(definition.ActionList).Length);
        Assert.Equal(7, definition.ServiceStateTable.Length);
    }

    [Fact]
    public void Missing_State_Table_Scpd_Throws()
    {
        // The arguments in this fixture have no relatedStateVariable, which the library rejects.
        Assert.Throws<InvalidDataException>(() => Parse("scpd/RenderingControl_1_missing_state_table.xml"));
    }
}
