using System.Net;
using System.Net.Http.Headers;
using System.Reflection;

namespace UpnpLibrary.Uda;

internal abstract class UpnpDiscoveryMessages
{
    public abstract int WriteDiscoveryRequest(Span<byte> buffer, IPEndPoint? hostEP, string searchTarget, string? friendlyName, TimeSpan maxDelay = default,
        string? cpuuid = null, string? appName = null, string? appVersion = null);

    protected static void AddFirstHeaders(HttpRequestMessage request, IPEndPoint hostEP)
    {
        request.Headers.Host = hostEP.ToString();
        request.Headers.Add("MAN", "\"ssdp:discover\"");
    }

    protected static void AddMXHeader(HttpRequestMessage request, TimeSpan maxDelay)
    {
        if (maxDelay.TotalSeconds < 1)
            maxDelay = TimeSpan.FromSeconds(1);
        request.Headers.Add("MX", ((int)maxDelay.TotalSeconds).ToString());
    }

    protected static void AddSearchTarget(HttpRequestMessage request, string searchTarget)
    {
        request.Headers.Add("ST", searchTarget);
    }

    protected static void AddUserAgent(HttpRequestMessage request, ProductInfoHeaderValue os, ProductInfoHeaderValue upnp, string? appName = null, string? appVersion = null)
    {
        request.Headers.UserAgent.Add(os);
        request.Headers.UserAgent.Add(upnp);
        request.Headers.UserAgent.Add(GetProductInfoHeaderValue(appName, appVersion));
    }

    private static ProductInfoHeaderValue GetProductInfoHeaderValue(string? appName, string? appVersion)
    {
        appName ??= AppDomain.CurrentDomain.FriendlyName;
        appVersion ??= Assembly.GetExecutingAssembly().GetName().Version?.ToString(2) ?? "0.0";
        return new ProductInfoHeaderValue(appName, appVersion);
    }

    protected static string GetRequestMessage(HttpRequestMessage request)
    {
        return $"""
            {request.Method} * HTTP/{request.Version}
            {request.Headers}

            """;
    }

}
