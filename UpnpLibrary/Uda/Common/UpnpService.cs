using System.Xml.Linq;
using UpnpLibrary.Uda.Common.Scp;

namespace UpnpLibrary.Uda.Common;

public record UpnpService(
    UpnpType ServiceType,
    string ServiceId,
    Uri ScpdUrl,
    Uri ControlUrl,
    Uri EventSubUrl)
{

    public static UpnpService Parse(XElement element, Uri baseUrl)
    {
        XNamespace ns = element.GetDefaultNamespace();  // Capture the namespace

        string GetRequiredElementValue(XElement parent, string name) =>
            parent.Element(ns + name)?.Value ?? throw new InvalidDataException($"Missing {name}");

        var serviceType = GetRequiredElementValue(element, "serviceType");
        var serviceId = GetRequiredElementValue(element, "serviceId");
        var scpdUrl = GetRequiredElementValue(element, "SCPDURL");
        var controlUrl = GetRequiredElementValue(element, "controlURL");
        var eventSubUrl = GetRequiredElementValue(element, "eventSubURL");

        return new UpnpService(
            serviceType,
            serviceId,
            new Uri(baseUrl, scpdUrl),
            new Uri(baseUrl, controlUrl),
            new Uri(baseUrl, eventSubUrl)
        );
    }
}


public static class UpnpServiceExtensions
{
    private static readonly HttpClient _httpClient = new(new SocketsHttpHandler() { PooledConnectionLifetime = TimeSpan.FromMinutes(2) });

    static UpnpServiceExtensions()
    {
        _httpClient.DefaultRequestHeaders.Clear();
    }

    public static async Task<ServiceControlPointDefinition> GetServiceDefinitionAsync(this UpnpService service, CancellationToken token = default)
    {
        var responseStream = await _httpClient.GetStreamAsync(service.ScpdUrl, token);
        var xDoc = await XDocument.LoadAsync(responseStream, LoadOptions.None, token);
        var definition = ServiceControlPointDefinition.Parse(xDoc.Root ?? throw new InvalidDataException());
        return definition;
    }

}