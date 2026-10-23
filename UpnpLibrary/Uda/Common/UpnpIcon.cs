using System.Xml.Linq;

namespace UpnpLibrary.Uda.Common;

public record UpnpIcon(Uri Url, string MimeType, int Width, int Height, int ColorDepth)
{
    public static UpnpIcon Parse(XElement element, Uri baseUrl)
    {
        string mimetype = element.Element(element.GetDefaultNamespace() + "mimetype")?.Value ?? throw new InvalidDataException();
        if (!mimetype.StartsWith("image"))
            throw new InvalidDataException();
        // Icon URLs are commonly relative to the description document (e.g. "/icon.jpg").
        Uri url = new(baseUrl, element.Element(element.GetDefaultNamespace() + "url")?.Value ?? throw new InvalidDataException());
        string width = element.Element(element.GetDefaultNamespace() + "width")?.Value ?? throw new InvalidDataException();
        string height = element.Element(element.GetDefaultNamespace() + "height")?.Value ?? throw new InvalidDataException();
        string depth = element.Element(element.GetDefaultNamespace() + "depth")?.Value ?? throw new InvalidDataException();
        return new UpnpIcon(url, mimetype, int.Parse(width), int.Parse(height), int.Parse(depth));
    }
}
