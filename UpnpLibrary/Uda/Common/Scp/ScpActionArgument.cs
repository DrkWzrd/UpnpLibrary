using System.Xml.Linq;

namespace UpnpLibrary.Uda.Common.Scp;

public record ScpActionArgument(string Name, ScpActionArgumentDirection Direction, bool RetVal, string RelatedStateVariable)
{

    public static ScpActionArgument Parse(XElement element)
    {
        XNamespace ns = element.GetDefaultNamespace();  // Capture the namespace

        string GetRequiredElementValue(XElement parent, string name) =>
            parent.Element(ns + name)?.Value ?? throw new InvalidDataException($"Missing {name}");

        var name = GetRequiredElementValue(element, "name");
        var direction = Enum.Parse<ScpActionArgumentDirection>(GetRequiredElementValue(element, "direction"), true);
        var relatedStateVariable = GetRequiredElementValue(element, "relatedStateVariable");
        var retVal = element.Element(ns + "retVal") is not null;

        return new ScpActionArgument(name, direction, retVal, relatedStateVariable);
    }
}
