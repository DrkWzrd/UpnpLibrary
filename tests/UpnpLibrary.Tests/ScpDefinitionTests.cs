using System.Collections.Immutable;
using System.Xml.Linq;
using UpnpLibrary.Uda.Common;
using UpnpLibrary.Uda.Common.SCP;
using Xunit;

namespace UpnpLibrary.Tests;

public class ScpDefinitionTests
{
    private const string ScpdXml = """
        <scpd xmlns="urn:schemas-upnp-org:device-1-0">
          <specVersion><major>1</major><minor>0</minor></specVersion>
          <actionList>
            <action>
              <name>SetTarget</name>
              <argumentList>
                <argument>
                  <name>newTargetValue</name>
                  <direction>in</direction>
                  <relatedStateVariable>Target</relatedStateVariable>
                </argument>
              </argumentList>
            </action>
            <action>
              <name>GetTarget</name>
            </action>
          </actionList>
          <serverState>
            <stateVariable sendEvents="no">
              <name>Target</name>
              <dataType>UI4</dataType>
              <defaultValue>0</defaultValue>
              <allowedValueList>
                <allowedValue>0</allowedValue>
                <allowedValue>1</allowedValue>
              </allowedValueList>
            </stateVariable>
            <stateVariable sendEvents="yes">
              <name>Volume</name>
              <dataType>UI4</dataType>
              <defaultValue>50</defaultValue>
              <allowedValueRange>
                <minimum>0</minimum>
                <maximum>100</maximum>
                <step>1</step>
              </allowedValueRange>
            </stateVariable>
          </serverState>
        </scpd>
        """;

    private static ServiceControlPointDefinition Parse()
        => ServiceControlPointDefinition.Parse(XElement.Parse(ScpdXml));

    [Fact]
    public void Parse_ExtractsSpecVersion()
    {
        Assert.Equal(new SpecVersion(1, 0), Parse().SpecVersion);
    }

    [Fact]
    public void Parse_ExtractsActions()
    {
        ServiceControlPointDefinition def = Parse();
        var actions = def.ActionList ?? ImmutableArray<ScpAction>.Empty;
        Assert.Equal(2, actions.Length);
        var first = actions.AsSpan()[0];
        Assert.Equal("SetTarget", first.Name);
        Assert.Single(first.ArgumentList ?? ImmutableArray<ScpActionArgument>.Empty);
    }

    [Fact]
    public void Parse_ExtractsAllowedValueList()
    {
        ScpStateVariable target = Parse().ServiceStateTable.Single(v => v.Name == "Target");
        Assert.Equal(new[] { "0", "1" }, target.AllowedValues);
    }

    [Fact]
    public void Parse_ExtractsAllowedValueRange()
    {
        ScpStateVariable volume = Parse().ServiceStateTable.Single(v => v.Name == "Volume");
        AllowedValueRange? range = volume.AllowedValueRange;
        Assert.True(range.HasValue);
        Assert.Equal(0L, range.Value.Minimum);
        Assert.Equal(100L, range.Value.Maximum);
        Assert.Equal(1L, range.Value.Step);
        Assert.True(volume.SendEvents);
    }
}
