using System.Collections.Immutable;
using System.Text;
using System.Xml;
using UpnpLibrary.Uda.Common;
using UpnpLibrary.Uda.Common.SCP;

namespace UpnpLibrary.Server;

/// <summary>
/// Serializes model records to UPnP XML: device description documents and SCP (service state table) documents.
/// </summary>
public static class UpnpDescriptionXmlWriter
{
    public static string WriteDescription(UpnpDescription description)
    {
        StringBuilder sb = new();
        using (XmlWriter w = CreateWriter(sb))
        {
            w.WriteStartElement("root", "urn:upnp-org:device-1-0");
            WriteSpecVersion(w, description.SpecVersion);
            w.WriteElementString("URLBase", description.UrlBase.OriginalString);
            WriteDevice(w, description.RootDevice);
            w.WriteEndElement();
        }
        return sb.ToString();
    }

    public static string WriteScp(ServiceControlPointDefinition scp)
    {
        StringBuilder sb = new();
        using (XmlWriter w = CreateWriter(sb))
        {
            w.WriteStartElement("scpd", "urn:upnp-org:service-1-0");
            WriteSpecVersion(w, scp.SpecVersion);
            ImmutableArray<ScpAction> actions = scp.ActionList ?? ImmutableArray<ScpAction>.Empty;
            if (actions.Length > 0)
            {
                w.WriteStartElement("actionList");
                foreach (ScpAction action in actions)
                {
                    w.WriteStartElement("action");
                    w.WriteElementString("name", action.Name);
                    ImmutableArray<ScpActionArgument> arguments = action.ArgumentList ?? ImmutableArray<ScpActionArgument>.Empty;
                    if (arguments.Length > 0)
                    {
                        w.WriteStartElement("argumentList");
                        foreach (ScpActionArgument argument in arguments)
                        {
                            w.WriteStartElement("argument");
                            w.WriteElementString("name", argument.Name);
                            w.WriteElementString("direction", argument.Direction.ToString().ToLowerInvariant());
                            w.WriteElementString("relatedStateVariable", argument.RelatedStateVariable);
                            if (argument.RetVal)
                                w.WriteElementString("retVal", "");
                            w.WriteEndElement();
                        }
                        w.WriteEndElement();
                    }
                    w.WriteEndElement();
                }
                w.WriteEndElement();
            }
            w.WriteStartElement("serviceStateTable");
            foreach (ScpStateVariable variable in scp.ServiceStateTable)
            {
                w.WriteStartElement("stateVariable");
                if (!variable.SendEvents)
                    w.WriteAttributeString("sendEvents", "no");
                if (variable.Multicast is not null)
                    w.WriteAttributeString("multicast", variable.Multicast.Value ? "yes" : "no");
                w.WriteElementString("name", variable.Name);
                w.WriteElementString("dataType", variable.DataType);
                if (variable.DefaultValue is not null)
                    w.WriteElementString("defaultValue", variable.DefaultValue);
                if (variable.AllowedValues is not null)
                {
                    w.WriteStartElement("allowedValueList");
                    foreach (string value in variable.AllowedValues)
                        w.WriteElementString("allowedValue", value);
                    w.WriteEndElement();
                }
                else if (variable.AllowedValueRange is not null)
                {
                    w.WriteStartElement("allowedValueRange");
                    w.WriteElementString("minimum", variable.AllowedValueRange.Value.Minimum.ToString());
                    w.WriteElementString("maximum", variable.AllowedValueRange.Value.Maximum.ToString());
                    if (variable.AllowedValueRange.Value.Step is not null)
                        w.WriteElementString("step", variable.AllowedValueRange.Value.Step.Value.ToString());
                    w.WriteEndElement();
                }
                w.WriteEndElement();
            }
            w.WriteEndElement();
        }
        return sb.ToString();
    }

    private static void WriteSpecVersion(XmlWriter w, SpecVersion version)
    {
        w.WriteStartElement("specVersion");
        w.WriteElementString("major", version.Major.ToString());
        w.WriteElementString("minor", version.Minor.ToString());
        w.WriteEndElement();
    }

    private static void WriteDevice(XmlWriter w, UpnpDevice device)
    {
        w.WriteStartElement("device");
        w.WriteElementString("deviceType", device.DeviceType.ToString());
        w.WriteElementString("friendlyName", device.FriendlyName);
        w.WriteElementString("manufacturer", device.Manufacturer);
        if (device.ManufacturerUrl is not null)
            w.WriteElementString("manufacturerURL", ToRelativeUrl(device.ManufacturerUrl));
        if (device.ModelDescription is not null)
            w.WriteElementString("modelDescription", device.ModelDescription);
        w.WriteElementString("modelName", device.ModelName);
        if (device.ModelNumber is not null)
            w.WriteElementString("modelNumber", device.ModelNumber);
        if (device.ModelUrl is not null)
            w.WriteElementString("modelURL", ToRelativeUrl(device.ModelUrl));
        if (device.SerialNumber is not null)
            w.WriteElementString("serialNumber", device.SerialNumber);
        w.WriteElementString("UDN", device.UniqueDeviceName.ToString());
        if (device.UniversalProductCode is not null)
            w.WriteElementString("UPC", device.UniversalProductCode);
        ImmutableArray<UpnpIcon> iconList = device.IconList ?? ImmutableArray<UpnpIcon>.Empty;
        if (iconList.Length > 0)
        {
            w.WriteStartElement("iconList");
            foreach (UpnpIcon icon in iconList)
                WriteIcon(w, icon);
            w.WriteEndElement();
        }
        ImmutableArray<UpnpService> serviceList = device.ServiceList ?? ImmutableArray<UpnpService>.Empty;
        if (serviceList.Length > 0)
        {
            w.WriteStartElement("serviceList");
            foreach (UpnpService service in serviceList)
                WriteService(w, service);
            w.WriteEndElement();
        }
        ImmutableArray<UpnpDevice> deviceList = device.DeviceList ?? ImmutableArray<UpnpDevice>.Empty;
        if (deviceList.Length > 0)
        {
            w.WriteStartElement("deviceList");
            foreach (UpnpDevice child in deviceList)
                WriteDevice(w, child);
            w.WriteEndElement();
        }
        if (device.PresentationUrl is not null)
            w.WriteElementString("presentationURL", ToRelativeUrl(device.PresentationUrl));
        w.WriteEndElement();
    }

    private static void WriteService(XmlWriter w, UpnpService service)
    {
        w.WriteStartElement("service");
        w.WriteElementString("serviceType", service.ServiceType.ToString());
        w.WriteElementString("serviceId", service.ServiceId);
        w.WriteElementString("SCPDURL", ToRelativeUrl(service.ScpdUrl));
        w.WriteElementString("controlURL", ToRelativeUrl(service.ControlUrl));
        w.WriteElementString("eventSubURL", ToRelativeUrl(service.EventSubUrl));
        w.WriteEndElement();
    }

    private static void WriteIcon(XmlWriter w, UpnpIcon icon)
    {
        // IconList is parsed without a namespace by UpnpDevice.Parse; opt out of the document default.
        w.WriteStartElement("icon", "");
        w.WriteElementString("url", ToRelativeUrl(icon.Url));
        w.WriteElementString("mimetype", icon.MimeType);
        w.WriteElementString("width", icon.Width.ToString());
        w.WriteElementString("height", icon.Height.ToString());
        w.WriteElementString("depth", icon.ColorDepth.ToString());
        w.WriteEndElement();
    }

    private static string ToRelativeUrl(Uri uri)
        => uri.IsAbsoluteUri && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            ? uri.GetComponents(UriComponents.PathAndQuery, UriFormat.UriEscaped)
            : uri.OriginalString;

    private static XmlWriter CreateWriter(StringBuilder sb)
    {
        XmlWriterSettings settings = new() { Indent = true, OmitXmlDeclaration = false };
        return XmlWriter.Create(sb, settings);
    }
}
