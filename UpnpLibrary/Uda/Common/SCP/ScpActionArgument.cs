using System.Xml.Linq;

namespace UpnpLibrary.Uda.Common.SCP;

public record ScpActionArgument(string Name, ScpActionArgumentDirection Direction, bool RetVal, string RelatedStateVariable)
{

    public static ScpActionArgument Parse(XElement element)
    {
        string name = element.Element(element.GetDefaultNamespace() + "name")?.Value ?? throw new InvalidDataException();
        ScpActionArgumentDirection direction = Enum.Parse<ScpActionArgumentDirection>(element.Element(element.GetDefaultNamespace() + "direction")?.Value ?? throw new InvalidDataException(), true);
        string relatedStateVariable = element.Element(element.GetDefaultNamespace() + "relatedStateVariable")?.Value ?? throw new InvalidDataException();
        bool retVal = element.Element(element.GetDefaultNamespace() + "retVal") is not null;
        return new ScpActionArgument(name, direction, retVal, relatedStateVariable);
    }
}
