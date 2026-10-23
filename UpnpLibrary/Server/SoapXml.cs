using System.Text;
using System.Xml.Linq;
using UpnpLibrary.Uda.Common.Error;

namespace UpnpLibrary.Server;

/// <summary>Builds and parses SOAP envelopes for UPnP control requests.</summary>
public static class SoapXml
{
    /// <summary>Parses a control request body; returns the action name and its in-arguments.</summary>
    public static (string actionName, IReadOnlyDictionary<string, string> arguments) ParseRequest(string body)
    {
        XDocument doc = XDocument.Parse(body);
        XElement? root = doc.Root;
        XElement? soapBody = root?.Elements().FirstOrDefault(e => e.Name.LocalName == "Body");
        XElement? actionElement = (soapBody?.Elements().FirstOrDefault()) ?? throw new InvalidDataException();

        string actionName = actionElement.Name.LocalName;
        if (actionName.EndsWith("Response", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException();
        // Most devices send "ActionRequest", but some real-world devices omit the suffix.
        if (actionName.EndsWith("Request", StringComparison.OrdinalIgnoreCase))
            actionName = actionName[..^"Request".Length];
        IReadOnlyDictionary<string, string> arguments = actionElement.Elements()
            .ToDictionary(e => e.Name.LocalName, e => e.Value);
        return (actionName, arguments);
    }

    public static string WriteResponseEnvelope(string serviceUrn, string actionName, IReadOnlyDictionary<string, string>? outArguments)
    {
        StringBuilder sb = new(512);
        _ = sb.Append(EnvelopeHeader);
        _ = sb.Append($"<u:{actionName}Response xmlns:u=\"{serviceUrn}\">");
        if (outArguments is not null)
        {
            foreach (KeyValuePair<string, string> kvp in outArguments)
                _ = sb.Append($"<{XmlEscape(kvp.Key)}>{XmlEscape(kvp.Value)}</{XmlEscape(kvp.Key)}>");
        }
        _ = sb.Append($"</u:{actionName}Response></s:Body></s:Envelope>");
        return sb.ToString();
    }

    public static string WriteFaultEnvelope(UpnpError error)
    {
        StringBuilder sb = new(256);
        _ = sb.Append(EnvelopeHeader);
        _ = sb.Append("<s:Fault><faultcode>s:Client</faultcode><faultstring>UPnPError</faultstring>");
        _ = sb.Append("<detail><UPnPError xmlns=\"urn:schemas-upnp-org:control-1-0\"><errorCode>");
        _ = sb.Append(error.ErrorCode);
        if (error.ErrorDescription is not null)
            _ = sb.Append($"</errorCode><errorDescription>{XmlEscape(error.ErrorDescription)}</errorDescription>");
        _ = sb.Append("</UPnPError></detail></s:Fault></s:Body></s:Envelope>");
        return sb.ToString();
    }

    private const string EnvelopeHeader =
        """
        <s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/" s:encodingStyle="http://schemas.xmlsoap.org/soap/encoding/"><s:Body>
        """;

    private static string XmlEscape(string s)
    {
        return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
    }
}
