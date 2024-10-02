using System.Net;
using System.Net.Mime;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Xml.Linq;
using UpnpLibrary.ControlPoints;
using UpnpLibrary.Uda.Common.Eventing;

namespace UpnpLibrary.Uda.Common;

internal class HttpUpnpEventSubscription : IUpnpEventSubscription
{

    private readonly HttpListener _httpListener;
    private readonly ServiceControlPointBase _scp;
    private readonly IPAddress _localIp;
    private TaskCompletionSource<Uri>? _tcs;

    internal string? SubscriptionIdentifier { get; set; }

    internal string? UpnpServerVersion { get; set; }

    private CancellationTokenSource? MasterCTS { get; set; }

    private bool IsListening { get; set; }

    public event EventHandler<UpnpEventNotificationResponse>? NotificationReceived;

    public HttpUpnpEventSubscription(ServiceControlPointBase scp, NetworkInterface localIpNIC)
    {
        _scp = scp;
        _httpListener = new HttpListener();
        _localIp = localIpNIC.GetIPProperties().UnicastAddresses.First(ua => ua.Address.AddressFamily == AddressFamily.InterNetwork).Address;

    }

    internal void SetSubscriptionDuration(TimeSpan timeOut)
    {
        if (MasterCTS is null)
            throw new InvalidOperationException("Something is wrong here");
        MasterCTS.CancelAfter(timeOut);
    }

    internal Task<Uri> StartListeningAsync(CancellationToken token)
    {
        if (IsListening)
            throw new InvalidOperationException();

        _tcs = new TaskCompletionSource<Uri>();
        _ = StartListeningPrivateAsync(token);
        return _tcs.Task;
    }

    internal async Task RefreshListeningAsync(CancellationToken token)
    {
        if (!IsListening)
            throw new InvalidOperationException();

        await StopListeningAsync();

        await StartListeningAsync(token);
    }

    internal async Task StopListeningAsync()
    {
        if (!IsListening)
            throw new InvalidOperationException();

        await MasterCTS!.CancelAsync();

        MasterCTS.Dispose();
        MasterCTS = null;
    }

    private Task StartListeningPrivateAsync(CancellationToken token = default)
    {
        MasterCTS = new CancellationTokenSource();
        var cts = CancellationTokenSource.CreateLinkedTokenSource(token, MasterCTS.Token);

        return CoreListening(cts.Token);
    }

    private async Task CoreListening(CancellationToken token = default)
    {
        try
        {
            var port = Utils.GetValidReplyTcpPort();
            var localEP = new IPEndPoint(_localIp, port);
            var callbackUrl = new Uri($"http://{localEP}/", UriKind.Absolute);
            _httpListener.Prefixes.Add(callbackUrl.ToString());
            _httpListener.Start();
            if (_tcs is null)
                throw new InvalidOperationException("Something is broken");

            _tcs.SetResult(callbackUrl);
            IsListening = true;
            while (!token.IsCancellationRequested)
            {
                var context = await _httpListener.GetContextAsync();
                if (UpnpServerVersion is null)
                    throw new InvalidOperationException("Server version not set.");
                var upnpResponse = GetNotificationResponse(UpnpServerVersion, context.Request);
                NotificationReceived?.Invoke(this, upnpResponse);
            }
            _httpListener.Stop();
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            _httpListener.Stop();
            IsListening = false;
        }
    }

    private static UpnpEventNotificationResponse GetNotificationResponse(string upnpVersion, HttpListenerRequest response)
    {
        return upnpVersion switch
        {
            "1.0" => GetNotificationResponsev1_0(response),
            "1.1" => GetNotificationResponsev1_1(response),
            "2.0" => GetNotificationResponsev2_0(response),
            _ => throw new InvalidOperationException()
        };
    }

    private static UpnpEventNotificationResponse GetNotificationResponsev1_0(HttpListenerRequest response)
    {
        if (!response.HttpMethod.Equals("NOTIFY", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The response method is not a notification.");

        ValidateHeader(response, "NT", "upnp:event");
        ValidateHeader(response, "NTS", "upnp:propchange");

        var sid = GetRequiredHeaderValue(response, "SID");
        if (!sid.StartsWith("uuid", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Invalid SId header.");

        var seq = uint.Parse(GetRequiredHeaderValue(response, "SEQ"));

        var propertySet = GetPropertySetFromResponse(response);

        return new UpnpEventNotificationResponse(null, sid, seq, null, null, null, null, propertySet);
    }

    private static UpnpEventNotificationResponse GetNotificationResponsev1_1(HttpListenerRequest response)
    {
        return Utils.MulticastEventingEndPoint.ToString().Equals(response.Headers["HOST"], StringComparison.OrdinalIgnoreCase)
                ? GetMulticastNotificationResponse(response)
                : GetUnicastNotificationResponse(response);
    }

    private static UpnpEventNotificationResponse GetNotificationResponsev2_0(HttpListenerRequest response)
    {
        return Utils.MulticastEventingEndPoint.ToString().Equals(response.Headers["HOST"], StringComparison.OrdinalIgnoreCase)
                ? GetMulticastNotificationResponse(response)
                : GetUnicastNotificationResponse(response);
    }

    private static UpnpEventNotificationResponse GetMulticastNotificationResponse(HttpListenerRequest response)
    {
        if (!response.HttpMethod.Equals("NOTIFY", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The response method is not a notification.");

        ValidateHeader(response, "NT", "upnp:event");
        ValidateHeader(response, "NTS", "upnp:propchange");

        var usn = GetRequiredHeaderValue(response, "USN");
        var svcid = GetRequiredHeaderValue(response, "SVCID");
        var seq = uint.Parse(GetRequiredHeaderValue(response, "SEQ"));
        var level = GetRequiredHeaderValue(response, "LVL");
        var bootId = int.Parse(GetRequiredHeaderValue(response, "BOOTID.UPNP.ORG"));

        var propertySet = GetPropertySetFromResponse(response);

        return new UpnpEventNotificationResponse(true, null, seq, usn, svcid, level, bootId, propertySet);
    }

    private static UpnpEventNotificationResponse GetUnicastNotificationResponse(HttpListenerRequest response)
    {
        if (!response.HttpMethod.Equals("NOTIFY", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The response method is not a notification.");

        ValidateHeader(response, "NT", "upnp:event");
        ValidateHeader(response, "NTS", "upnp:propchange");

        var sid = GetRequiredHeaderValue(response, "SID");
        if (!sid.StartsWith("uuid", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException();

        var seq = uint.Parse(GetRequiredHeaderValue(response, "SEQ"));
        var propertySet = GetPropertySetFromResponse(response);

        return new UpnpEventNotificationResponse(false, sid, seq, null, null, null, null, propertySet);
    }

    private static void ValidateHeader(HttpListenerRequest response, string header, string expectedValue)
    {
        var headerValue = response.Headers.GetValues(header)?.First().Trim();
        if (!string.Equals(headerValue, expectedValue, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"{header} header has an unexpected value ({headerValue ?? "null"}; expected: {expectedValue}).");
    }

    private static string GetRequiredHeaderValue(HttpListenerRequest response, string header)
    {
        return response.Headers.GetValues(header)?.First().Trim() ?? throw new InvalidDataException($"{header} header not found.");
    }

    private static Dictionary<string, string> GetPropertySetFromResponse(HttpListenerRequest response)
    {
        if (MediaTypeNames.Application.Xml.Equals(response.ContentType, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"The content type is not valid ({response.ContentType})");

        using var reader = new StreamReader(response.InputStream, response.ContentEncoding);

        var xmlContent = XDocument.Load(reader);
        if (xmlContent?.Root is null)
            throw new InvalidDataException("Invalid xml document.");

        if (!xmlContent.Root.Attributes().Any(atr => atr.IsNamespaceDeclaration && atr.Value == Utils.UpnpEvent1_0Ns.NamespaceName))
            throw new InvalidDataException("Invalid xml document content.");

        return xmlContent.Root.Elements(Utils.UpnpEvent1_0Ns + "property").ToDictionary(xE => xE.Name.LocalName, xE => xE.Value);
    }

    public void Dispose()
    {
        SubscriptionIdentifier = null;
        UpnpServerVersion = null;
        MasterCTS?.Cancel();
        MasterCTS?.Dispose();
        _httpListener.Abort();
        GC.SuppressFinalize(this);
    }

    public async Task<TimeSpan?> RenewSubscriptionAsync(TimeSpan requestedTimeout, CancellationToken cancellationToken = default)
    {
        var acceptedTimeout = await _scp.SendSubscriptionRenewalRequestAsync(this, requestedTimeout, cancellationToken);

        if (acceptedTimeout is not null)
            SetSubscriptionDuration(acceptedTimeout.Value);

        return acceptedTimeout;
    }

    public async Task UnsubscribeAsync(CancellationToken cancellationToken = default)
    {
        var unsubscribed = await _scp.SendUnsubscriptionRequestAsync(this, cancellationToken);
        if (!unsubscribed)
            return;
        await StopListeningAsync();
    }
}
