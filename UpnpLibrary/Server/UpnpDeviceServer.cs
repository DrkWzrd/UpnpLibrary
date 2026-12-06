using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Globalization;
using System.Net;
using System.Net.Mime;
using System.Text;
using UpnpLibrary.Uda.Common;
using UpnpLibrary.Uda.Common.Control.Actions;
using UpnpLibrary.Uda.Common.Control.Responses.Contents;
using UpnpLibrary.Uda.Common.SCP;

namespace UpnpLibrary.Server;

/// <summary>
/// Full UPnP device server: serves the description document over HTTP, dispatches
/// control (SOAP) and eventing (SUBSCRIBE/NOTIFY) requests to their services, and
/// advertises the device over SSDP.
/// </summary>
public sealed class UpnpDeviceServer : IAsyncDisposable
{
    public delegate Task<ActionResponseContent> ActionHandler(UpnpType service, UdaAction action);

    private readonly HttpListener _listener;
    private readonly UpnpDescription _description;
    private readonly Dictionary<UpnpType, ServiceControlPointDefinition> _scps;
    private readonly ActionHandler _actionHandler;
    private readonly SsdpServer _ssdp;
    private readonly UpnpEventServer _events;
    private readonly ConcurrentDictionary<string, (byte[] Data, string MimeType)> _icons = new(StringComparer.OrdinalIgnoreCase);
    private Task? _requestLoop;

    public UpnpEventServer Events => _events;

    /// <summary>
    /// Registers the bytes for an icon declared in the description document; it is served at the icon's URL.
    /// </summary>
    public void SetIcon(UpnpIcon icon, byte[] data)
    {
        _icons[icon.Url.AbsolutePath] = (data, icon.MimeType);
    }

    public UpnpDescription Description => _description;

    public ImmutableArray<UpnpService> Services
    {
        get
        {
            return _description.RootDevice.ServiceList ?? [];
        }
    }

    public UpnpDeviceServer(int port, string host, UpnpDescription description, ActionHandler actionHandler,
        IDictionary<UpnpType, ServiceControlPointDefinition>? scpDefinitions = null, string? serverHeader = null, HttpClient? httpClient = null,
        int maxConsecutiveFailures = UpnpEventServer.DefaultMaxConsecutiveFailures)
    {
        _description = description;
        _actionHandler = actionHandler;
        _scps = (scpDefinitions ?? new Dictionary<UpnpType, ServiceControlPointDefinition>())
            .ToDictionary(kvp => kvp.Key, kvp => kvp.Value);
        _events = new UpnpEventServer(description.RootDevice.UniqueDeviceName, httpClient, maxConsecutiveFailures);
        _ssdp = new SsdpServer(description.UrlBase, description.RootDevice.UniqueDeviceName,
            Services.Select(s => s.ServiceType), serverHeader: serverHeader);
        _listener = new HttpListener();
        _listener.Prefixes.Add($"{Uri.UriSchemeHttp}://{host}:{port}/");
    }

    public Task StartAsync(CancellationToken token = default)
    {
        _listener.Start();
        _requestLoop = Task.Run(RequestLoopAsync, token);
        return _ssdp.StartAsync(token);
    }

    public async ValueTask DisposeAsync()
    {
        Task? loop = _requestLoop;
        _listener.Stop();
        if (loop is not null)
        {
            try { await loop; } catch { /* expected on shutdown */ }
        }
        await _ssdp.DisposeAsync();
        _events.Dispose();
        _listener.Close();
    }

    private async Task RequestLoopAsync()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext context;
            try { context = await _listener.GetContextAsync(); }
            catch
            {
                return;
            }
            _ = Task.Run(() => HandleAsync(context));
        }
    }

    private async Task HandleAsync(HttpListenerContext context)
    {
        HttpListenerRequest request = context.Request;
        HttpListenerResponse response = context.Response;
        try
        {
            string path = request.Url?.AbsolutePath ?? "/";
            bool headOnly = request.HttpMethod == HttpMethod.Head.Method;
            if (request.HttpMethod == HttpMethod.Get.Method || headOnly)
            {
                if (path == "/" || path == "/description.xml")
                {
                    WriteXml(response, UpnpDescriptionXmlWriter.WriteDescription(_description), headOnly);
                    return;
                }
                if (_icons.TryGetValue(path, out (byte[] Data, string MimeType) iconContent))
                {
                    WriteBytes(response, iconContent.Data, iconContent.MimeType, headOnly);
                    return;
                }
                foreach (UpnpService service in Services)
                {
                    if (path == service.ScpdUrl.AbsolutePath && _scps.TryGetValue(service.ServiceType, out ServiceControlPointDefinition? scp))
                    {
                        WriteXml(response, UpnpDescriptionXmlWriter.WriteScp(scp), headOnly);
                        return;
                    }
                }
            }
            else
            {
                foreach (UpnpService service in Services)
                {
                    if (path == service.ControlUrl.AbsolutePath && request.HttpMethod == HttpMethod.Post.Method)
                    {
                        await HandleControlAsync(service, context);
                        return;
                    }
                    if (path == service.EventSubUrl.AbsolutePath)
                    {
                        HandleEventing(service, context);
                        return;
                    }
                }
            }
            response.StatusCode = 404;
            response.Close();
        }
        catch
        {
            try
            {
                response.StatusCode = 500;
                response.Close();
            }
            catch
            {
                // Response already gone.
            }
        }
    }

    private async Task HandleControlAsync(UpnpService service, HttpListenerContext context)
    {
        HttpListenerResponse response = context.Response;
        string body;
        using (StreamReader reader = new(context.Request.InputStream, Encoding.UTF8))
            body = await reader.ReadToEndAsync();

        (string actionName, IReadOnlyDictionary<string, string> arguments) parsed;
        try { parsed = SoapXml.ParseRequest(body); }
        catch
        {
            response.StatusCode = 400;
            response.Close();
            return;
        }

        IReadOnlyDictionary<string, object> arguments = parsed.arguments.ToDictionary(kvp => kvp.Key, kvp => (object)kvp.Value);
        UdaAction action = new(service.ServiceType.ToString(), parsed.actionName, arguments);
        ActionResponseContent content = await _actionHandler(service.ServiceType, action);
        string actionName = content.ActionName ?? parsed.actionName;
        string envelope = content.IsSuccess
            ? SoapXml.WriteResponseEnvelope(service.ServiceType.ToString(), actionName, content.OutArguments)
            : SoapXml.WriteFaultEnvelope(content.Error ?? throw new InvalidDataException("Action reported failure without an error."));
        WriteXml(response, envelope);
    }

    private void HandleEventing(UpnpService service, HttpListenerContext context)
    {
        HttpListenerRequest request = context.Request;
        HttpListenerResponse response = context.Response;
        if (request.HttpMethod == "SUBSCRIBE")
        {
            string? sidHeader = request.Headers["SID"];
            TimeSpan timeout = ParseTimeout(request.Headers["TIMEOUT"]) ?? TimeSpan.FromHours(1);
            string? sid;
            if (sidHeader is not null && sidHeader.Length > 0)
            {
                // Tables 4-4/4-5: a SID together with NT or CALLBACK is an incompatible-header error.
                if (request.Headers["NT"] is not null || request.Headers["CALLBACK"] is not null)
                {
                    response.StatusCode = 400;
                    response.Close();
                    return;
                }
                // Table 4-5: 412 when the SID does not correspond to a known, un-expired subscription.
                sid = _events.TryRenew(sidHeader, service.ServiceType, timeout) ? sidHeader : null;
            }
            else
            {
                // Table 4-4: 412 when CALLBACK is missing or not a valid HTTP URL,
                // or when NT does not equal upnp:event.
                Uri? callbackUrl = ParseCallback(request.Headers["CALLBACK"]);
                Uri? requestUrl = request.Url;
                if (callbackUrl is null || requestUrl is null || request.Headers["NT"] != "upnp:event")
                {
                    response.StatusCode = 412;
                    response.Close();
                    return;
                }
                // UPnP 2.0 (2020), 4.1.1: a delivery URL not on the same network segment as the
                // fully qualified event subscription URL shall not be accepted.
                if (!UpnpEventServer.IsCallbackOnSameNetworkSegment(requestUrl, callbackUrl))
                {
                    response.StatusCode = 412;
                    response.Close();
                    return;
                }
                (sid, _) = _events.Subscribe(service.ServiceType, callbackUrl, timeout);
            }
            if (sid is null)
            {
                response.StatusCode = 412;
                response.Close();
                return;
            }
            response.StatusCode = 200;
            response.Headers.Add("SID", sid);
            response.Headers.Add("TIMEOUT", $"second-{(int)timeout.TotalSeconds}");
            response.Close();
        }
        else if (request.HttpMethod == "UNSUBSCRIBE")
        {
            string? sid = request.Headers["SID"];
            bool removed = sid is not null && _events.Unsubscribe(sid);
            response.StatusCode = removed ? 200 : 412;
            response.Close();
        }
        else
        {
            response.StatusCode = 405;
            response.Close();
        }
    }

    private static void WriteXml(HttpListenerResponse response, string xml, bool headOnly = false)
    {
        WriteBytes(response, Encoding.UTF8.GetBytes(xml), MediaTypeNames.Text.Xml, headOnly);
    }

    private static void WriteBytes(HttpListenerResponse response, byte[] buffer, string contentType, bool headOnly = false)
    {
        response.StatusCode = 200;
        response.ContentType = contentType;
        response.ContentLength64 = buffer.Length;
        response.KeepAlive = true;
        if (!headOnly)
            response.OutputStream.Write(buffer, 0, buffer.Length);
        response.Close();
    }

    private static Uri? ParseCallback(string? header)
    {
        if (header is null)
            return null;
        string value = header.Trim().Trim('<', '>');
        return Uri.TryCreate(value, UriKind.Absolute, out Uri? uri) ? uri : null;
    }

    private static TimeSpan? ParseTimeout(string? header)
    {
        if (header is null)
            return null;
        string first = header.Split(',')[0].Trim();
        if (first.Equals("infinite", StringComparison.OrdinalIgnoreCase))
            return TimeSpan.MaxValue;
        const string prefix = "second-";
        if (first.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
            double.TryParse(first[prefix.Length..], NumberStyles.Float, CultureInfo.InvariantCulture, out double seconds))
        {
            return TimeSpan.FromSeconds(seconds);
        }
        return null;
    }
}
