using System.Collections.Immutable;
using System.Xml.Linq;

namespace UpnpLibrary.Uda.Common.Scp;

public record ScpAction(string Name, IReadOnlyCollection<ScpActionArgument>? ArgumentList = null)
{

    public static ScpAction Parse(XElement element)
    {
        XNamespace ns = element.GetDefaultNamespace();  // Capture the namespace

        string GetRequiredElementValue(XElement parent, string name) =>
            parent.Element(ns + name)?.Value ?? throw new InvalidDataException($"Missing {name}");

        var name = GetRequiredElementValue(element, "name");

        var arguments = element.Descendants(ns + "argument")
                               .Select(ScpActionArgument.Parse)
                               .ToImmutableList();

        return new ScpAction(name, arguments);
    }


}
