using System.Xml.Linq;
using UpnpLibrary.Uda.Common;
using UpnpLibrary.Uda.Common.SCP;

namespace UpnpLibrary.ControlPoints;

public static class ServiceControlPoint
{
    // Overload allowing injection of IHttpClientFactory or shared Client
    public static async Task<IServiceControlPoint> GetControlPointAsync(UpnpService service, string? appName, string? appVersion, HttpClient? sharedClient = null, CancellationToken token = default)
    {
        // If no client provided, create one (Beware of lifecycle!)
        HttpClient client = sharedClient ?? new HttpClient();

        // Note: If we create the client here locally, we might need to dispose it inside the CP.
        // Ideally, the caller should always provide the client.

        if (sharedClient is null) client.DefaultRequestHeaders.Clear();

        // Fetch SCPD using the client
        Stream responseStream = await client.GetStreamAsync(service.ScpdUrl, token);
        XDocument xDoc = await XDocument.LoadAsync(responseStream, LoadOptions.None, token);
        ServiceControlPointDefinition definition = ServiceControlPointDefinition.Parse(xDoc.Root ?? throw new InvalidDataException());

        appName ??= AppDomain.CurrentDomain.FriendlyName;
        appVersion ??= System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(2) ?? "0.0";

        return GetControlPoint(definition.SpecVersion.Major, definition.SpecVersion.Minor, service, definition, client, appName, appVersion);
    }

    private static IServiceControlPoint GetControlPoint
        (int major, int minor, UpnpService service, ServiceControlPointDefinition definition, HttpClient client, string appName, string appVersion)
    {
        return (major, minor) switch
        {
            (1, 0) => new ServiceControlPoint1_0(service, definition, client, appName, appVersion),
            (1, 1) => new ServiceControlPoint1_1(service, definition, client, appName, appVersion),
            (2, 0) => new ServiceControlPoint2_0(service, definition, client, appName, appVersion),
            _ => throw new NotSupportedException($"UPnP Version {major}.{minor} not supported"),
        };
    }
}