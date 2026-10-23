using System.Collections.Immutable;
using System.Data;
using System.Xml.Linq;

namespace UpnpLibrary.Uda.Common;

public record UpnpDevice(
    UpnpType DeviceType,
    string FriendlyName,
    string Manufacturer,
    Uri? ManufacturerUrl,
    string? ModelDescription,
    string ModelName,
    string? ModelNumber,
    Uri? ModelUrl,
    string? SerialNumber,
    UniqueDeviceName UniqueDeviceName,
    string? UniversalProductCode,
    ImmutableArray<UpnpIcon>? IconList,
    ImmutableArray<UpnpService>? ServiceList,
    ImmutableArray<UpnpDevice>? DeviceList,
    Uri? PresentationUrl)
{

    public bool IsRootDevice { get; init; }

    public UpnpDescription? UpnpDescription { get; internal set; }

    public UpnpDevice? FindDevice(UniqueDeviceName udn)
    {
        return FindDevice(this, udn);
    }

    public UpnpService? FindService(UniqueServiceName usn)
    {
        return FindService(this, usn.Target);
    }

    public UpnpService? FindService(Target target)
    {
        return target.IsDevice ? throw new ArgumentException("The target is not a service.", nameof(target)) : FindService(this, target);
    }

    private static UpnpDevice? FindDevice(UpnpDevice parent, UniqueDeviceName udn)
    {
        if (parent.UniqueDeviceName == udn)
            return parent;
        if (parent.DeviceList is not null)
        {
            foreach (UpnpDevice device in parent.DeviceList)
            {
                UpnpDevice? found = FindDevice(device, udn);
                if (found is not null) return found;
            }
        }

        return null;
    }

    private static UpnpService? FindService(UpnpDevice parent, Target target)
    {
        if (parent.ServiceList is not null)
        {
            foreach (UpnpService service in parent.ServiceList)
            {
                if (service.ServiceType == target.Type)
                    return service;
            }
        }

        if (parent.DeviceList is not null)
        {
            foreach (UpnpDevice device in parent.DeviceList)
            {
                UpnpService? found = FindService(device, target);
                if (found is not null) return found;
            }
        }

        return null;
    }

    /// <summary>
    /// All icons in this device's tree (its own icon list first, then child devices' icons).
    /// </summary>
    public IEnumerable<UpnpIcon> GetIcons()
    {
        foreach (UpnpIcon icon in IconList ?? [])
            yield return icon;
        if (DeviceList is not null)
        {
            foreach (UpnpDevice child in DeviceList)
                foreach (UpnpIcon icon in child.GetIcons())
                    yield return icon;
        }
    }

    public static UpnpDevice Parse(XElement element, Uri baseUrl, bool isRoot = false)
    {
        string deviceType = element.Element(element.GetDefaultNamespace() + "deviceType")?.Value ?? throw new InvalidDataException();
        string friendlyName = element.Element(element.GetDefaultNamespace() + "friendlyName")?.Value ?? throw new InvalidDataException();
        string manufacturer = element.Element(element.GetDefaultNamespace() + "manufacturer")?.Value ?? throw new InvalidDataException();
        Uri? manufacturerUrl = Uri.TryCreate(element.Element(element.GetDefaultNamespace() + "manufacturerURL")?.Value, default, out Uri? manu) ? manu : null;
        string? modelDescription = element.Element(element.GetDefaultNamespace() + "modelDescription")?.Value;
        // Real-world devices sometimes omit modelName; treat it as optional.
        string modelName = element.Element(element.GetDefaultNamespace() + "modelName")?.Value ?? "";
        string? modelNumber = element.Element(element.GetDefaultNamespace() + "modelNumber")?.Value;
        Uri? modelUrl = Uri.TryCreate(element.Element(element.GetDefaultNamespace() + "modelURL")?.Value, default, out Uri? mod) ? mod : null;
        string? serialNumber = element.Element(element.GetDefaultNamespace() + "serialNumber")?.Value;
        string udn = element.Element(element.GetDefaultNamespace() + "UDN")?.Value ?? throw new InvalidDataException();
        string? upc = element.Element(element.GetDefaultNamespace() + "UPC")?.Value;
        XElement? iconListElement = element.Element(element.GetDefaultNamespace() + "iconList");
        ImmutableArray<UpnpIcon>? iconList = iconListElement?.Elements(element.GetDefaultNamespace() + "icon").Select(xE => UpnpIcon.Parse(xE, baseUrl)).ToImmutableArray();
        XElement? serviceListElement = element.Element(element.GetDefaultNamespace() + "serviceList");
        ImmutableArray<UpnpService>? services = serviceListElement?.Elements(element.GetDefaultNamespace() + "service").Select(xE => UpnpService.Parse(xE, baseUrl)).ToImmutableArray();
        XElement? deviceListElement = element.Element(element.GetDefaultNamespace() + "deviceList");
        ImmutableArray<UpnpDevice>? devices = deviceListElement?.Elements(element.GetDefaultNamespace() + "device").Select(xE => Parse(xE, baseUrl)).ToImmutableArray();
        Uri? presentationUrl = Uri.TryCreate(element.Element(element.GetDefaultNamespace() + "presentationURL")?.Value, default, out Uri? pre) ? pre : null;

        return new UpnpDevice(deviceType, friendlyName, manufacturer, manufacturerUrl, modelDescription, modelName, modelNumber, modelUrl, serialNumber, udn, upc, iconList, services, devices, presentationUrl)
        {
            IsRootDevice = isRoot
        };
    }

}
