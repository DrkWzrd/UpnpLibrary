using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Xml.Linq;
using UpnpLibrary.Uda.Common.Eventing.Responses;

namespace UpnpLibrary;

public class HttpUpnpNotificationListener : IUpnpEventNotificationListener
{

    // Standard UPnP namespace
    private static readonly XNamespace NsEvent = "urn:schemas-upnp-org:event-1-0";

    private readonly HttpListener _hListener;

    // Use strict Private scope setters or logic-based derivation
    public Uri CallbackUrl { get; }
    public string? SubscriptionIdentifier { get; private set; } // Fixed Typo
    public bool IsListening { get; private set; }

    private CancellationTokenSource? _masterCts;

    public event EventHandler<UpnpEventNotificationMessage>? NotificationReceived;

    public HttpUpnpNotificationListener(NetworkInterface interfaceOfLocalIP)
    {
        // 1. Safer Port Selection Strategy
        IPAddress localAddress = interfaceOfLocalIP.GetIPProperties().UnicastAddresses
            .First(ua => ua.Address.AddressFamily == AddressFamily.InterNetwork).Address;

        int port = GetFreeTcpPort();

        // Note: Using IPAddress in prefix requires running as Admin on Windows usually. 
        // It is often safer to use "+" or "*" if internal, but specific IP is fine if permissions allow.
        IPEndPoint localEP = new(localAddress, port);
        CallbackUrl = new Uri($"http://{localEP}/");

        _hListener = new HttpListener();
        _hListener.Prefixes.Add(CallbackUrl.ToString());
    }

    public Task StartListeningAsync(string subscriptionIdentifier, TimeSpan duration, CancellationToken token = default)
    {
        if (IsListening) throw new InvalidOperationException("Already listening.");

        SubscriptionIdentifier = subscriptionIdentifier;

        _ = StartListeningPrivateAsync(duration, token);
        return Task.CompletedTask;
    }

    public async Task RefreshListeningAsync(TimeSpan duration, CancellationToken token = default)
    {
        if (!IsListening) throw new InvalidOperationException("Not listening.");

        // Just refresh the internal timeout mechanism, don't stop the HTTP listener entirely
        // But based on your logic, full restart:
        await StopListeningAsync();
        _ = StartListeningPrivateAsync(duration, token);
    }

    public async Task StopListeningAsync()
    {
        if (!IsListening) return;

        _masterCts?.Cancel();
        _hListener.Stop(); // Force stop immediately
        IsListening = false;

        // Allow small grace period for tasks to unwind if needed
        await Task.Delay(10);
    }

    private Task StartListeningPrivateAsync(TimeSpan duration, CancellationToken token)
    {
        _masterCts = new CancellationTokenSource();

        // Combine external token, duration timeout, and manual stop
        CancellationTokenSource linkedCts = CancellationTokenSource.CreateLinkedTokenSource(token, _masterCts.Token);
        linkedCts.CancelAfter(duration); // Auto-cancel after duration (Renewal needed)

        _ = CoreListening(linkedCts.Token);
        return Task.CompletedTask;
    }

    private async Task CoreListening(CancellationToken token)
    {
        try
        {
            _hListener.Start();
            IsListening = true;

            while (!token.IsCancellationRequested)
            {
                // 2. Use WaitAsync or check cancellation to break the await
                // HttpListener doesn't natively support cancellation on GetContextAsync well in older .NET
                // But disposing the listener breaks this await.
                HttpListenerContext context = await _hListener.GetContextAsync();

                try
                {
                    // Process
                    UpnpEventNotificationMessage message = ParseNotification(context.Request);

                    // Fire Event
                    NotificationReceived?.Invoke(this, message);

                    // 3. CRITICAL FIX: Send 200 OK back to device
                    context.Response.StatusCode = 200;
                    context.Response.StatusDescription = "OK";
                }
                catch (Exception)
                {
                    // Log error?
                    context.Response.StatusCode = 500; // Internal Error
                }
                finally
                {
                    context.Response.Close();
                }
            }
        }
        catch (HttpListenerException) { /* Listener stopped/aborted */ }
        catch (ObjectDisposedException) { /* Listener disposed */ }
        catch (OperationCanceledException) { /* Token cancelled */ }
        finally
        {
            IsListening = false;
            if (_hListener.IsListening) _hListener.Stop();
        }
    }

    private static UpnpEventNotificationMessage ParseNotification(HttpListenerRequest request)
    {
        ValidateRequest(request);

        // Note: We removed the Multicast logic because HttpListener is TCP-only. 
        // Multicast UPnP (UDP) cannot be received here.

        (string? sid, uint seq) = GetHeaders(request);

        // 4. CRITICAL FIX: Correct XML Parsing
        XDocument xmlContent;
        using (Stream stream = request.InputStream)
        {
            xmlContent = XDocument.Load(stream);
        }

        if (xmlContent.Root is null) throw new InvalidDataException("Empty XML");

        // Parse Property Set
        // Structure: <propertyset><property><VARNAME>VALUE</VARNAME></property></propertyset>
        Dictionary<string, string> propertySet = xmlContent.Root
            .Elements(NsEvent + "property")
            .Select(p => p.Elements().FirstOrDefault()) // Get the child element (The variable name)
            .Where(e => e is not null)
            .ToDictionary(e => e!.Name.LocalName, e => e!.Value);

        return new UpnpEventNotificationMessage(false, sid, seq, null, null, null, null, propertySet);
    }

    private static void ValidateRequest(HttpListenerRequest request)
    {
        if (request.HttpMethod != "NOTIFY") throw new InvalidOperationException("Method not NOTIFY");

        string? nt = request.Headers["NT"];
        string? nts = request.Headers["NTS"];

        if (string.IsNullOrWhiteSpace(nt) || !nt.Contains("upnp:event", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Invalid NT header");

        if (string.IsNullOrWhiteSpace(nts) || !nts.Contains("upnp:propchange", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Invalid NTS header");
    }

    private static (string sid, uint seq) GetHeaders(HttpListenerRequest request)
    {
        string? sid = request.Headers["SID"];
        string? seqStr = request.Headers["SEQ"];

        return string.IsNullOrEmpty(sid) || !sid.StartsWith("uuid:", StringComparison.OrdinalIgnoreCase)
            ? throw new InvalidDataException("Invalid SID")
            : !uint.TryParse(seqStr, out uint seq) ? throw new InvalidDataException("Invalid SEQ") : (sid, seq);
    }

    private static string GetUpnpVersionFromServer(string server)
    {
        // Keep simple or use Regex
        if (string.IsNullOrEmpty(server)) return "1.0"; // Default
        // Simple heuristic
        return server.Contains("UPnP/1.1") ? "1.1" : server.Contains("UPnP/2.0") ? "2.0" : "1.0";
    }

    // 5. Simplified Port Selection (Ephemerals)
    private static int GetFreeTcpPort()
    {
        using Socket socket = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        // Bind to port 0, let OS assign
        socket.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)socket.LocalEndPoint!).Port;
    }

    public void Dispose()
    {
        StopListeningAsync().Wait();
        _masterCts?.Dispose();
        ((IDisposable)_hListener).Dispose();
        GC.SuppressFinalize(this);
    }
}