using System.Collections.Immutable;
using System.Xml.Linq;

namespace UpnpLibrary.Uda.Common.Scp;

public record ServiceControlPointDefinition(SpecVersion SpecVersion, IReadOnlyCollection<ScpAction>? ActionList, IReadOnlyCollection<ScpStateVariable> ServiceStateTable)
{

    public static ServiceControlPointDefinition Parse(XElement element)
    {
        XNamespace ns = element.GetDefaultNamespace();

        string GetRequiredElementValue(XElement parent, string name) =>
            parent.Element(ns + name)?.Value ?? throw new InvalidDataException($"Missing {name}.");

        var sVersion = element.Element(ns + "specVersion") ?? throw new InvalidDataException("Missing specVersion.");

        var major = GetRequiredElementValue(sVersion, "major");
        var minor = GetRequiredElementValue(sVersion, "minor");
        var scpdVersion = new SpecVersion(int.Parse(major), int.Parse(minor));

        var actionsList = element.Element(ns + "actionList");

        var actions = actionsList?
            .Elements(ns + "action")
            .Select(ScpAction.Parse)
            .ToImmutableList();

        var serviceStateTable = element.Descendants(ns + "stateVariable")
                                       .Select(ScpStateVariable.Parse)
                                       .ToImmutableList();

        return new ServiceControlPointDefinition(scpdVersion, actions, serviceStateTable);
    }

}
