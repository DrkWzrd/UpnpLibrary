using System.Buffers;
using System.IO.Pipelines;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Xml.Linq;
using UpnpLibrary.Uda.Common.Eventing;

namespace UpnpLibrary;

/// <summary>
/// High-performance UPnP event notification listener using System.IO.Pipelines for efficient HTTP parsing.
/// Implements TCP-based listener that receives NOTIFY requests from UPnP devices.
/// </summary>
/// <remarks>
/// This implementation uses <see cref="TcpListener"/> with <see cref="PipeReader"/> for zero-allocation
/// header parsing and efficient buffer management. Thread-safe for concurrent operations.
/// </remarks>
public sealed class HttpUpnpNotificationListener : IUpnpEventNotificationListener, IAsyncDisposable, IDisposable
{
    private static readonly XNamespace NsEvent = "urn:schemas-upnp-org:event-1-0";

    private readonly TcpListener _tcpListener;
    private CancellationTokenSource? _masterCts;
    private int _isDisposed; // 0 = alive, 1 = disposed; guarded by Interlocked
    private readonly SemaphoreSlim _stateLock = new(1, 1);

    private bool IsDisposed => Volatile.Read(ref _isDisposed) == 1;

    public Uri CallbackUrl { get; private set; }
    public string? SubscriptionIdentifier { get; private set; }
    public bool IsListening { get; private set; }

    public event EventHandler<UpnpEventNotificationMessage>? NotificationReceived;

    /// <summary>
    /// Initializes a new instance of the <see cref="HttpUpnpNotificationListener"/> class.
    /// </summary>
    /// <param name="interfaceOfLocalIP">The network interface to bind the listener to.</param>
    /// <exception cref="InvalidOperationException">Thrown when no IPv4 address is found on the interface.</exception>
    public HttpUpnpNotificationListener(NetworkInterface interfaceOfLocalIP)
    {
        // Get Local IP
        IPAddress localAddress = interfaceOfLocalIP.GetIPProperties().UnicastAddresses
            .First(ua => ua.Address.AddressFamily == AddressFamily.InterNetwork).Address;

        // Create TcpListener bound to port 0 (OS will assign free port when started)
        _tcpListener = new TcpListener(localAddress, 0);

        // Store the address - port will be assigned when listener starts
        CallbackUrl = new Uri($"{Uri.UriSchemeHttp}://{localAddress}:0/"); // Temporary, updated on Start
    }

    async Task IUpnpEventNotificationListener.StartListeningAsync(string subscriptionIdentifier, TimeSpan duration, CancellationToken token)
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(subscriptionIdentifier);

        await _stateLock.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (IsListening) throw new InvalidOperationException("Already listening.");

            SubscriptionIdentifier = subscriptionIdentifier;

            // Start the TcpListener now (not in constructor)
            _tcpListener.Start();

            // Capture the actual assigned port and update CallbackUrl
            int assignedPort = ((IPEndPoint)_tcpListener.LocalEndpoint).Port;
            IPAddress localAddress = ((IPEndPoint)_tcpListener.LocalEndpoint).Address;
            CallbackUrl = new Uri($"{Uri.UriSchemeHttp}://{localAddress}:{assignedPort}/");

            _masterCts = new CancellationTokenSource();

            // Combine external token, duration timeout, and manual stop
            CancellationTokenSource linkedCts = CancellationTokenSource.CreateLinkedTokenSource(token, _masterCts.Token);
            linkedCts.CancelAfter(duration); // Auto-cancel after duration (Renewal needed)

            IsListening = true;

            // Run the accept loop in the background
            _ = AcceptLoopAsync(linkedCts.Token);
        }
        finally
        {
            _stateLock.Release();
        }
    }

    async Task IUpnpEventNotificationListener.RefreshListeningAsync(TimeSpan duration, CancellationToken token)
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);

        await _stateLock.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (!IsListening) throw new InvalidOperationException("Not listening.");

            // Full restart to match Document 2 behavior
            string? currentSid = SubscriptionIdentifier;

            _stateLock.Release(); // Release before calling Stop to avoid deadlock
            await ((IUpnpEventNotificationListener)this).StopListeningAsync().ConfigureAwait(false);
            await _stateLock.WaitAsync(token).ConfigureAwait(false);

            if (currentSid != null)
            {
                _stateLock.Release(); // Release before calling Start to avoid deadlock
                await ((IUpnpEventNotificationListener)this).StartListeningAsync(currentSid, duration, token).ConfigureAwait(false);
                await _stateLock.WaitAsync(token).ConfigureAwait(false);
            }
        }
        finally
        {
            _stateLock.Release();
        }
    }

    async Task IUpnpEventNotificationListener.StopListeningAsync()
    {
        if (IsDisposed || !IsListening) return;

        await _stateLock.WaitAsync().ConfigureAwait(false);
        try
        {
            if (!IsListening) return;

            _masterCts?.Cancel();
            _tcpListener.Stop(); // Force stop immediately
            IsListening = false;

            // Allow small grace period for tasks to unwind if needed
            await Task.Delay(10).ConfigureAwait(false);
        }
        finally
        {
            _stateLock.Release();
        }
    }

    private async Task AcceptLoopAsync(CancellationToken token)
    {
        try
        {
            while (!token.IsCancellationRequested)
            {
                // Accept generic TCP client
                using TcpClient client = await _tcpListener.AcceptTcpClientAsync(token);

                // Handle request in background (fire and forget) so we don't block new connections
                _ = HandleClientAsync(client, token);
            }
        }
        catch (OperationCanceledException) { /* Shutting down */ }
        catch (SocketException) { /* Listener stopped */ }
        catch (ObjectDisposedException) { /* Listener disposed concurrently */ }
        finally
        {
            IsListening = false;
            try
            {
                if (_tcpListener.Server.IsBound)
                {
                    _tcpListener.Stop();
                }
            }
            catch (ObjectDisposedException) { /* Listener disposed concurrently */ }
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken token)
    {
        await using NetworkStream stream = client.GetStream();
        PipeReader reader = PipeReader.Create(stream);

        try
        {
            // Parse Headers using Pipelines
            List<string> headerLines = await ReadHeadersWithPipelinesAsync(reader, token).ConfigureAwait(false);
            if (headerLines.Count == 0)
            {
                await SendResponseAsync(stream, 400, "Bad Request").ConfigureAwait(false);
                return;
            }

            string[] requestLine = headerLines[0].Split(' ');
            if (requestLine.Length < 2 || requestLine[0] != "NOTIFY")
            {
                await SendResponseAsync(stream, 400, "Bad Request").ConfigureAwait(false);
                return;
            }

            Dictionary<string, string> headers = ParseHeaders(headerLines);

            ValidateUpnpHeaders(headers);
            (string sid, uint seq) = GetSidAndSeq(headers);

            // Parse Body using AsStream to consume remaining pipe data.
            // AsStream takes ownership of the reader; disposing the stream
            // completes it, so no separate CompleteAsync is needed.
            await using (Stream pipeStream = reader.AsStream(leaveOpen: true))
            {
                XDocument xmlContent = await XDocument.LoadAsync(pipeStream, LoadOptions.None, token).ConfigureAwait(false);
                ProcessXmlAndNotify(xmlContent, sid, seq);
            }

            await SendResponseAsync(stream, 200, "OK").ConfigureAwait(false);
        }
        catch (InvalidOperationException)
        {
            await SendResponseAsync(stream, 400, "Bad Request").ConfigureAwait(false);
        }
        catch (InvalidDataException)
        {
            await SendResponseAsync(stream, 400, "Bad Request").ConfigureAwait(false);
        }
        catch (Exception)
        {
            await SendResponseAsync(stream, 500, "Internal Server Error").ConfigureAwait(false);
        }
    }

    private static Dictionary<string, string> ParseHeaders(List<string> headerLines)
    {
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in headerLines.Skip(1))
        {
            int colonIndex = line.IndexOf(':');
            if (colonIndex > 0 && colonIndex < line.Length - 1)
            {
                string key = line[..colonIndex].Trim();
                string value = line[(colonIndex + 1)..].Trim();
                headers[key] = value;
            }
        }
        return headers;
    }

    private static async Task<List<string>> ReadHeadersWithPipelinesAsync(PipeReader reader, CancellationToken token)
    {
        List<string> lines = [];

        while (true)
        {
            // Read available data from the pipe
            ReadResult result = await reader.ReadAsync(token).ConfigureAwait(false);
            ReadOnlySequence<byte> buffer = result.Buffer;

            try
            {
                // Process all lines currently in the buffer
                while (TryReadLine(ref buffer, out string? line))
                {
                    if (string.IsNullOrEmpty(line))
                        return lines;

                    lines.Add(line);
                }

                // If we are done processing the buffer but haven't found the empty line yet,
                // we check if the pipe is completed (connection closed unexpectedly).
                if (result.IsCompleted) break;
            }
            finally
            {
                // Tell the Pipe we consumed up to where we parsed (buffer.Start),
                // and inspected up to the end (buffer.End).
                reader.AdvanceTo(buffer.Start, buffer.End);
            }
        }

        return lines;
    }

    // Helper to slice the buffer efficiently
    private static bool TryReadLine(ref ReadOnlySequence<byte> buffer, out string? line)
    {
        // Look for a newline character
        SequencePosition? position = buffer.PositionOf((byte)'\n');

        if (position == null)
        {
            line = default;
            return false;
        }

        // Slice the buffer from start to the newline
        var lineSlice = buffer.Slice(0, position.Value);

        // Decode the string (and trim the trailing \r if present)
        line = Encoding.UTF8.GetString(lineSlice).TrimEnd('\r');

        // Update the buffer to skip past the line + the newline character
        // We effectively "consume" this line from the sequence
        buffer = buffer.Slice(buffer.GetPosition(1, position.Value));

        return true;
    }

    private static async Task SendResponseAsync(NetworkStream stream, int code, string reason)
    {
        string response = $"HTTP/1.1 {code} {reason}\r\n" +
                          "Content-Length: 0\r\n" +
                          "Connection: close\r\n\r\n";

        int byteCount = Encoding.UTF8.GetByteCount(response);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(byteCount);
        try
        {
            Encoding.UTF8.GetBytes(response, buffer);
            await stream.WriteAsync(buffer.AsMemory(0, byteCount)).ConfigureAwait(false);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    private static void ValidateUpnpHeaders(Dictionary<string, string> headers)
    {
        if (!headers.TryGetValue("NT", out string? nt) || string.IsNullOrWhiteSpace(nt) || !nt.Contains("upnp:event", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Invalid NT header");

        if (!headers.TryGetValue("NTS", out string? nts) || string.IsNullOrWhiteSpace(nts) || !nts.Contains("upnp:propchange", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Invalid NTS header");
    }

    private static (string sid, uint seq) GetSidAndSeq(Dictionary<string, string> headers)
    {
        string? sid = headers.TryGetValue("SID", out string? value) ? value : null;
        string? seqStr = headers.TryGetValue("SEQ", out string? value1) ? value1 : null;

        if (string.IsNullOrEmpty(sid) || !sid.StartsWith("uuid:", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Invalid SID");

        if (!uint.TryParse(seqStr, out uint seq))
            throw new InvalidDataException("Invalid SEQ");

        return (sid, seq);
    }

    private void ProcessXmlAndNotify(XDocument xmlContent, string sid, uint seq)
    {
        if (xmlContent.Root is null)
            throw new InvalidDataException("Empty XML root element");

        Dictionary<string, string> propertySet = xmlContent.Root
            .Elements(NsEvent + "property")
            .Select(p => p.Elements().FirstOrDefault())
            .OfType<XElement>() // Better than Where(e => e is not null) - removes nulls and casts
            .ToDictionary(e => e.Name.LocalName, e => e.Value);

        var message = new UpnpEventNotificationMessage(false, sid, seq, null, null, null, null, propertySet);
        NotificationReceived?.Invoke(this, message);
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _isDisposed, 1) == 1) return;

        try
        {
            await ((IUpnpEventNotificationListener)this).StopListeningAsync().ConfigureAwait(false);
        }
        finally
        {
            DisposeCore();
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _isDisposed, 1) == 1) return;

        // Synchronous stop without blocking: cancel + force-stop the listener.
        // (Awaiting here would risk deadlock on non-thread-pool contexts.)
        _masterCts?.Cancel();
        IsListening = false;

        DisposeCore();
    }

    private void DisposeCore()
    {
        _tcpListener.Stop();
        _tcpListener.Dispose();

        if (_masterCts is { } cts)
        {
            cts.Dispose();
            _masterCts = null;
        }

        _stateLock.Dispose();
    }
}