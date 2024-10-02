using System.Net.Mime;
using System.Xml.Linq;

namespace UpnpLibrary.Uda.Common;

public record UpnpIcon(Uri Url, string MimeType, int Width, int Height, int ColorDepth)
{
    public static UpnpIcon Parse(XElement element)
    {
        XNamespace ns = element.GetDefaultNamespace();  // Capture the namespace

        string GetRequiredValue(XElement parent, string name) =>
            parent.Element(ns + name)?.Value ?? throw new InvalidDataException($"Missing {name}");

        var mimetype = GetRequiredValue(element, "mimetype");

        if (!mimetype.StartsWith(nameof(MediaTypeNames.Image), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Invalid mimetype.");

        return new UpnpIcon(
            new Uri(GetRequiredValue(element, "url")),
            mimetype,
            int.Parse(GetRequiredValue(element, "width")),
            int.Parse(GetRequiredValue(element, "height")),
            int.Parse(GetRequiredValue(element, "depth"))
        );
    }
}
