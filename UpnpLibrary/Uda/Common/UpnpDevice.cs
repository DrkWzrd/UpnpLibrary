using System.Collections.Immutable;
using System.Data;
using System.Xml.Linq;
using UpnpLibrary.Uda.Common;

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
    IReadOnlyCollection<UpnpIcon>? IconList,
    IReadOnlyCollection<UpnpService>? ServiceList,
    IReadOnlyCollection<UpnpDevice>? DeviceList,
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
        if (target.IsDevice)
            throw new ArgumentException("The target is not a service.");

        return FindService(this, target);
    }

    private static UpnpDevice? FindDevice(UpnpDevice parent, UniqueDeviceName udn)
    {
        if (parent.UniqueDeviceName == udn)
            return parent;
        if (parent.DeviceList is not null)
            foreach (var device in parent.DeviceList)
                return FindDevice(device, udn);
        return null;
    }

    private static UpnpService? FindService(UpnpDevice parent, Target target)
    {
        if (parent.ServiceList is not null)
            foreach (var service in parent.ServiceList)
                if (service.ServiceType == target.Type)
                    return service;
        if (parent.DeviceList is not null)
            foreach (var device in parent.DeviceList)
                return FindService(device, target);
        return null;
    }

    public static UpnpDevice Parse(XElement element, Uri baseUrl, bool isRoot = false)
    {
        XNamespace ns = element.GetDefaultNamespace();

        string GetRequiredElementValue(XElement parent, string name) =>
            parent.Element(ns + name)?.Value ?? throw new InvalidDataException($"Missing {name}");

        string? GetOptionalElementValue(XElement parent, string name) =>
            parent.Element(ns + name)?.Value;

        Uri? GetOptionalUri(XElement parent, string name) =>
            Uri.TryCreate(GetOptionalElementValue(parent, name), UriKind.Absolute, out var uri) ? uri : null;

        var iconList = element.Element(ns + "iconList")?
                            .Elements(ns + "icon")
                            .Select(UpnpIcon.Parse)
                            .ToImmutableList();

        var services = element.Element(ns + "serviceList")?
                            .Elements(ns + "service")
                            .Select(xE => UpnpService.Parse(xE, baseUrl))
                            .ToImmutableList();

        var devices = element.Element(ns + "deviceList")?
                            .Elements(ns + "device")
                            .Select(xE => Parse(xE, baseUrl))
                            .ToImmutableList();

        return new UpnpDevice(
            GetRequiredElementValue(element, "deviceType"),
            GetRequiredElementValue(element, "friendlyName"),
            GetRequiredElementValue(element, "manufacturer"),
            GetOptionalUri(element, "manufacturerURL"),
            GetOptionalElementValue(element, "modelDescription"),
            GetRequiredElementValue(element, "modelName"),
            GetOptionalElementValue(element, "modelNumber"),
            GetOptionalUri(element, "modelURL"),
            GetOptionalElementValue(element, "serialNumber"),
            GetRequiredElementValue(element, "UDN"),
            GetOptionalElementValue(element, "UPC"),
            iconList,
            services,
            devices,
            GetOptionalUri(element, "presentationURL"))
        {
            IsRootDevice = isRoot
        };
    }

}
