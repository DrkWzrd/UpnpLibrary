using System.Collections.Immutable;
using System.Xml.Linq;

namespace UpnpLibrary.Uda.Common.SCP;

public record ScpAction(string Name, ImmutableArray<ScpActionArgument>? ArgumentList = null)
{

    public static ScpAction Parse(XElement element)
    {
        string name = element.Element(element.GetDefaultNamespace() + "name")!.Value;
        ImmutableArray<ScpActionArgument>? arguments = element.Descendants(element.GetDefaultNamespace() + "argument")?.Select(ScpActionArgument.Parse).ToImmutableArray();
        return new ScpAction(name, arguments);
    }

}
