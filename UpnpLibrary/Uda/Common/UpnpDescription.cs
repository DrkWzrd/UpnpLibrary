using System.Xml.Linq;
using UpnpLibrary.Uda.Common;

namespace UpnpLibrary.Uda.Common;

public record UpnpDescription(
    SpecVersion SpecVersion,
    Uri UrlBase,
    UpnpDevice RootDevice)
{

    public UpnpDevice? FindDevice(UniqueDeviceName udn)
    {
        return RootDevice.FindDevice(udn);
    }

    public UpnpService? FindService(UniqueServiceName usn)
    {
        return RootDevice.FindService(usn);
    }

    public UpnpService? FindService(Target target)
    {
        return target.IsDevice ? throw new ArgumentException(string.Empty, nameof(target)) : RootDevice.FindService(target);
    }

    public static UpnpDescription Parse(XElement element, string baseUrl)
    {
        XNamespace ns = element.GetDefaultNamespace();  // Capture the namespace

        string GetRequiredElementValue(XElement parent, string name) =>
            parent.Element(ns + name)?.Value ?? throw new InvalidDataException($"Missing {name}");

        string? GetOptionalElementValue(XElement parent, string name) =>
            parent.Element(ns + name)?.Value;

        var sVersion = element.Element(ns + "specVersion")
                       ?? throw new InvalidDataException("Missing specVersion.");

        var major = GetRequiredElementValue(sVersion, "major");
        var minor = GetRequiredElementValue(sVersion, "minor");
        var specVersion = new SpecVersion(int.Parse(major), int.Parse(minor));

        var urlBase = new Uri(GetOptionalElementValue(element, "URLBase") ?? baseUrl, UriKind.Absolute);

        var rootDeviceElement = element.Element(ns + "device")
                               ?? throw new InvalidDataException("Missing root device");

        var rootDevice = UpnpDevice.Parse(rootDeviceElement, urlBase, true);

        var upnpDescription = new UpnpDescription(specVersion, urlBase, rootDevice);
        rootDevice.UpnpDescription = upnpDescription;

        return upnpDescription;
    }


}