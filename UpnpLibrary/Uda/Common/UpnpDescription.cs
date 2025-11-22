using System.Xml.Linq;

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
        XElement? sVersion = element.Element(element.GetDefaultNamespace() + "specVersion");
        string major = sVersion?.Element(element.GetDefaultNamespace() + "major")?.Value ?? throw new InvalidDataException();
        string minor = sVersion?.Element(element.GetDefaultNamespace() + "minor")?.Value ?? throw new InvalidDataException();
        SpecVersion specVersion = new(int.Parse(major), int.Parse(minor));
        Uri urlBase = new(element.Element(element.GetDefaultNamespace() + "URLBase")?.Value ?? baseUrl, UriKind.Absolute);
        UpnpDevice rootDevice = UpnpDevice.Parse(element.Element(element.GetDefaultNamespace() + "device") ?? throw new InvalidDataException(), urlBase, true);
        UpnpDescription upnpd = new(specVersion, urlBase, rootDevice);
        rootDevice.UpnpDescription = upnpd;
        return upnpd;
    }

}