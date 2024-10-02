using System.Reflection;
using System.Xml.Linq;
using UpnpLibrary.Uda.Common;
using UpnpLibrary.Uda.Common.Scp;

namespace UpnpLibrary.ControlPoints;

public static class ServiceControlPoint
{

    public static async Task<IServiceControlPoint> GetControlPoint(UpnpService service, string? appName, string? appVersion, CancellationToken token = default)
    {
        using var hClient = new HttpClient();
        hClient.DefaultRequestHeaders.Clear();
        var responseStream = await hClient.GetStreamAsync(service.ScpdUrl, token);
        var xDoc = await XDocument.LoadAsync(responseStream, LoadOptions.None, token);
        var definition = ServiceControlPointDefinition.Parse(xDoc.Root ?? throw new InvalidDataException());

        appName ??= AppDomain.CurrentDomain.FriendlyName;
        appVersion ??= Assembly.GetExecutingAssembly().GetName().Version?.ToString(2) ?? "0.0";

        return GetControlPoint(definition.SpecVersion.Major, definition.SpecVersion.Minor, service, definition, appName, appVersion);
    }

    private static IServiceControlPoint GetControlPoint
        (int major, int minor, UpnpService service, ServiceControlPointDefinition definition, string appName, string appVersion)
    {
        return (major, minor) switch
        {
            (1, 0) => new ServiceControlPoint1_0(service, definition, appName, appVersion),
            (1, 1) => new ServiceControlPoint1_1(service, definition, appName, appVersion),
            (2, 0) => new ServiceControlPoint2_0(service, definition, appName, appVersion),
            _ => throw new NotSupportedException(),
        };
    }
}
