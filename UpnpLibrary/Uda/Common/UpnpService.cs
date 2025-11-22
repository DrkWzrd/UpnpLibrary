using System.Xml.Linq;

namespace UpnpLibrary.Uda.Common;

public record UpnpService(UpnpType ServiceType, string ServiceId, Uri ScpdUrl, Uri ControlUrl, Uri EventSubUrl)
{

    public static UpnpService Parse(XElement element, Uri baseUrl)
    {
        string serviceType = element.Element(element.GetDefaultNamespace() + "serviceType")?.Value ?? throw new InvalidDataException();
        string serviceId = element.Element(element.GetDefaultNamespace() + "serviceId")?.Value ?? throw new InvalidDataException();
        string scpdUrl = element.Element(element.GetDefaultNamespace() + "SCPDURL")?.Value ?? throw new InvalidDataException();
        string controlUrl = element.Element(element.GetDefaultNamespace() + "controlURL")?.Value ?? throw new InvalidDataException();
        string eventSubUrl = element.Element(element.GetDefaultNamespace() + "eventSubURL")?.Value ?? throw new InvalidDataException();

        return new UpnpService(serviceType, serviceId, new Uri(baseUrl, scpdUrl), new Uri(baseUrl, controlUrl), new Uri(baseUrl, eventSubUrl));
    }
}