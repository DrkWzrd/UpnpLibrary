using System.Collections.Immutable;
using System.Xml.Linq;

namespace UpnpLibrary.Uda.Common.SCP;

public record ServiceControlPointDefinition(SpecVersion SpecVersion, ImmutableArray<ScpAction>? ActionList, ImmutableArray<ScpStateVariable> ServiceStateTable)
{

    public static ServiceControlPointDefinition Parse(XElement element)
    {
        XElement sVersion = element.Element(element.GetDefaultNamespace() + "specVersion") ?? throw new InvalidDataException();
        string major = sVersion.Element(element.GetDefaultNamespace() + "major")?.Value ?? throw new InvalidDataException();
        string minor = sVersion.Element(element.GetDefaultNamespace() + "minor")?.Value ?? throw new InvalidDataException();
        SpecVersion scpdVersion = new(int.Parse(major), int.Parse(minor));
        XElement? actionsList = element.Element(element.GetDefaultNamespace() + "actionList");
        ImmutableArray<ScpAction>? actions = actionsList?.Elements(element.GetDefaultNamespace() + "action").Select(ScpAction.Parse).ToImmutableArray();
        ImmutableArray<ScpStateVariable> serviceStateTable = [.. element.Descendants(element.GetDefaultNamespace() + "stateVariable").Select(ScpStateVariable.Parse)];

        return new ServiceControlPointDefinition(scpdVersion, actions, serviceStateTable);
    }

}
