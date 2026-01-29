using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Xml.Linq;
using UpnpLibrary.Uda.Common.Eventing.Responses;

namespace UpnpLibrary;

public class HttpUpnpNotificationListener : IUpnpEventNotificationListener, IAsyncDisposable
{
    private static readonly XNamespace NsEvent = "urn:schemas-upnp-org:event-1-0";

    // Replaces HttpListener
    private WebApplication? _webApp;

    private readonly IPAddress _localAddress;

    public Uri? CallbackUrl { get; private set; }
    public string? SubscriptionIdentifier { get; private set; }

    // Kestrel manages the listening state internally, but we can track our wrapper state
    public bool IsListening => _webApp != null;

    public event EventHandler<UpnpEventNotificationMessage>? NotificationReceived;

    public HttpUpnpNotificationListener(NetworkInterface interfaceOfLocalIP)
    {
        // Extract the specific IPv4 address from the interface provided
        _localAddress = interfaceOfLocalIP.GetIPProperties().UnicastAddresses
            .First(ua => ua.Address.AddressFamily == AddressFamily.InterNetwork).Address;
    }

    public async Task StartListeningAsync(string subscriptionIdentifier, TimeSpan duration, CancellationToken token = default)
    {
        if (IsListening) throw new InvalidOperationException("Already listening.");

        SubscriptionIdentifier = subscriptionIdentifier;

        // 1. Configure the generic host builder for Kestrel
        var builder = WebApplication.CreateBuilder();

        // 2. Suppress default logging to keep the library quiet (optional)
        builder.Logging.ClearProviders();

        // 3. Configure Kestrel to listen on the specific Interface IP and Port 0 (Dynamic)
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.Listen(_localAddress, 0);
        });

        _webApp = builder.Build();

        // 4. Map the specific HTTP Method (NOTIFY)
        // This replaces the "while" loop and context parsing
        _webApp.MapMethods("/", new[] { "NOTIFY" }, HandleNotifyRequest);

        // 5. Start the server (Non-blocking)
        await _webApp.StartAsync(token);

        // 6. Retrieve the actual port assigned by the OS
        var serverAddresses = _webApp.Services.GetRequiredService<IServerAddressesFeature>();
        var address = serverAddresses.Addresses.First(); // Format: http://192.168.x.x:54321

        CallbackUrl = new Uri(address);
    }

    private async Task HandleNotifyRequest(HttpContext context)
    {
        try
        {
            // Validate Headers
            ValidateRequest(context.Request);
            (string sid, uint seq) = GetHeaders(context.Request);

            // Parse XML Body
            // Kestrel streams the body; we load it directly
            XDocument xmlContent = await XDocument.LoadAsync(context.Request.Body, LoadOptions.None, context.RequestAborted);

            if (xmlContent.Root is null) throw new InvalidDataException("Empty XML");

            // Parse Property Set
            Dictionary<string, string> propertySet = xmlContent.Root
                .Elements(NsEvent + "property")
                .Select(p => p.Elements().FirstOrDefault())
                .Where(e => e is not null)
                .ToDictionary(e => e!.Name.LocalName, e => e!.Value);

            var message = new UpnpEventNotificationMessage(false, sid, seq, null, null, null, null, propertySet);

            // Fire Event
            NotificationReceived?.Invoke(this, message);

            // Send 200 OK
            context.Response.StatusCode = 200;
        }
        catch (Exception ex)
        {
            // Log error if you have a logger
            // Internal Server Error prevents the device from thinking it succeeded if parsing failed
            context.Response.StatusCode = 500;
        }
    }

    public async Task RefreshListeningAsync(TimeSpan duration, CancellationToken token = default)
    {
        // With HttpListener, you had to restart to handle timeouts. 
        // With Kestrel, the server stays up. You likely only need to update 
        // your subscription renewal logic elsewhere. 
        // If "Refresh" implies a full network restart in your logic:
        await StopListeningAsync();
        await StartListeningAsync(SubscriptionIdentifier!, duration, token);
    }

    public async Task StopListeningAsync()
    {
        if (_webApp is not null)
        {
            await _webApp.StopAsync();
            await _webApp.DisposeAsync();
            _webApp = null;
        }
    }

    // Header Validation Logic (Adapted for HttpContext)
    private static void ValidateRequest(HttpRequest request)
    {
        // Kestrel handles method routing, but double check doesn't hurt
        if (request.Method != "NOTIFY") throw new InvalidOperationException("Method not NOTIFY");

        string? nt = request.Headers["NT"];
        string? nts = request.Headers["NTS"];

        if (string.IsNullOrWhiteSpace(nt) || !nt.Contains("upnp:event", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Invalid NT header");

        if (string.IsNullOrWhiteSpace(nts) || !nts.Contains("upnp:propchange", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Invalid NTS header");
    }

    private static (string sid, uint seq) GetHeaders(HttpRequest request)
    {
        string? sid = request.Headers["SID"];
        string? seqStr = request.Headers["SEQ"];

        if (string.IsNullOrEmpty(sid) || !sid.StartsWith("uuid:", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Invalid SID");

        if (!uint.TryParse(seqStr, out uint seq))
            throw new InvalidDataException("Invalid SEQ");

        return (sid, seq);
    }

    public async ValueTask DisposeAsync()
    {
        await StopListeningAsync();
        GC.SuppressFinalize(this);
    }

    // Define dummy interface if not available in context to make code compile for this example
    public void Dispose()
    {
        // Sync dispose wrapper for IDisposable compatibility
        StopListeningAsync().GetAwaiter().GetResult();
        GC.SuppressFinalize(this);
    }
}