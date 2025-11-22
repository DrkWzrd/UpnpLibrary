using System.Xml.Linq;

namespace UpnpLibrary.Uda.Common.SCP;

public record ScpActionArgument(string Name, ScpActionArgumentDirection Direction, bool RetVal, string RelatedStateVariable)
{

    public static ScpActionArgument Parse(XElement element)
    {
        string name = element.Element(element.GetDefaultNamespace() + "name")!.Value;
        ScpActionArgumentDirection direction = Enum.Parse<ScpActionArgumentDirection>(element.Element(element.GetDefaultNamespace() + "direction")!.Value, true);
        string relatedStateVariable = element.Element(element.GetDefaultNamespace() + "relatedStateVariable")!.Value;
        bool retVal = element.Element(element.GetDefaultNamespace() + "retVal") is not null;
        return new ScpActionArgument(name, direction, retVal, relatedStateVariable);
    }
}
