using System.Collections.Immutable;
using System.Net;
using System.Net.Sockets;
using System.Text;
using UpnpLibrary.Uda;
using UpnpLibrary.Uda.Common;

namespace UpnpLibrary.Server;

/// <summary>
/// SSDP server role: advertises the device with periodic NOTIFY alive messages,
/// answers M-SEARCH requests with 200 OK responses, and sends NOTIFY byebye on shutdown.
/// </summary>
public sealed class SsdpServer : IAsyncDisposable
{
    private readonly Uri _location;
    private readonly UniqueDeviceName _udn;
    private readonly ImmutableArray<UpnpType> _services;
    private readonly int _maxAge;
    private readonly string _server;
    private UdpClient? _socket;
    private CancellationTokenSource? _cts;
    private Task? _receiveLoop;
    private Task? _refreshLoop;
    private int _bootId;

    public SsdpServer(Uri location, UniqueDeviceName udn, IEnumerable<UpnpType> services, int maxAgeSeconds = 1800, string? serverHeader = null)
    {
        _location = location;
        _udn = udn;
        _services = services.ToImmutableArray();
        _maxAge = maxAgeSeconds;
        _server = serverHeader ?? "UpnpLibrary/1.0";
    }

    public Task StartAsync(CancellationToken token = default)
    {
        if (_socket is not null)
            throw new InvalidOperationException("The SSDP server is already started.");

        UdpClient socket = new(AddressFamily.InterNetwork);
        socket.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        socket.Client.Bind(new IPEndPoint(IPAddress.Any, 0));
        try
        {
            socket.JoinMulticastGroup(Utils.MulticastEP.Address);
        }
        catch (SocketException)
        {
            // Best effort: without the multicast group M-SEARCH requests are not seen,
            // but direct access (description/control/eventing) keeps working.
        }
        _socket = socket;
        _cts = new CancellationTokenSource();
        _bootId = Random.Shared.Next(1, int.MaxValue);
        _receiveLoop = Task.Run(() => ReceiveLoopAsync(_cts.Token));
        _refreshLoop = Task.Run(() => RefreshLoopAsync(_cts.Token));
        return SendAliveAsync();
    }

    public async ValueTask DisposeAsync()
    {
        CancellationTokenSource? cts = _cts;
        if (cts is null)
            return;

        UdpClient? socket = _socket;
        if (socket is not null)
        {
            try
            {
                foreach ((string usn, string nt) in Advertisements)
                {
                    string message = BuildNotify(usn, nt, $"{nt}:cancel", _location, _server, _bootId, 0);
                    byte[] buffer = Encoding.UTF8.GetBytes(message);
                    await socket.SendAsync(buffer, buffer.Length, Utils.MulticastEP);
                }
            }
            catch
            {
                // Best effort: the device may already be unreachable.
            }
        }

        cts.Cancel();
        if (_receiveLoop is not null)
        {
            try { await _receiveLoop; } catch { /* expected on shutdown */ }
        }
        if (_refreshLoop is not null)
        {
            try { await _refreshLoop; } catch { /* expected on shutdown */ }
        }
        cts.Dispose();
        socket?.Dispose();
    }

    private async Task SendAliveAsync()
    {
        UdpClient socket = _socket ?? throw new InvalidOperationException("The SSDP server is not started.");
        foreach ((string usn, string nt) in Advertisements)
        {
            string message = BuildNotify(usn, nt, $"{_udn.Uuid}:notify", _location, _server, _bootId, _maxAge);
            byte[] buffer = Encoding.UTF8.GetBytes(message);
            await socket.SendAsync(buffer, buffer.Length, Utils.MulticastEP);
        }
    }

    private async Task RefreshLoopAsync(CancellationToken token)
    {
        TimeSpan refresh = TimeSpan.FromSeconds(_maxAge * 0.8);
        while (!token.IsCancellationRequested)
        {
            try { await Task.Delay(refresh, token); }
            catch (OperationCanceledException) { return; }
            _bootId = _bootId is int.MaxValue ? 1 : _bootId + 1;
            await SendAliveAsync();
        }
    }

    private async Task ReceiveLoopAsync(CancellationToken token)
    {
        UdpClient socket = _socket ?? throw new InvalidOperationException("The SSDP server is not started.");
        while (!token.IsCancellationRequested)
        {
            UdpReceiveResult result;
            try { result = await socket.ReceiveAsync(token); }
            catch (OperationCanceledException) { return; }
            catch (ObjectDisposedException) { return; }
            catch (SocketException) { continue; }

            try
            {
                string? message = FindMatchingSearchMessage(Encoding.UTF8.GetString(result.Buffer));
                if (message is null)
                    continue;
                byte[] response = Encoding.UTF8.GetBytes(message);
                await socket.SendAsync(response, response.Length, result.RemoteEndPoint);
            }
            catch
            {
                // A malformed packet must not kill the loop.
            }
        }
    }

    /// <summary>Returns the 200 OK response to send for the given M-SEARCH message, or null when it does not match this device.</summary>
    internal string? FindMatchingSearchMessage(string message)
    {
        string[] lines = message.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length == 0 || !lines[0].ToUpperInvariant().StartsWith("M-SEARCH"))
            return null;

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string line in lines.Skip(1))
        {
            int idx = line.IndexOf(':');
            if (idx > 0)
                headers[line[..idx].Trim()] = line[(idx + 1)..].Trim();
        }
        string st = headers.GetValueOrDefault("ST", "");
        string usn = headers.GetValueOrDefault("USN", "");

        foreach ((string advertisedUsn, string nt) in Advertisements)
        {
            if (st == nt || usn == advertisedUsn)
                return BuildSearchResponse(st, advertisedUsn, _location, _server, _maxAge);
        }
        return null;
    }

    private ImmutableArray<(string usn, string nt)> Advertisements
    {
        get
        {
            var list = new List<(string, string)>(2 + _services.Length * 2)
            {
                ($"{_udn}::upnp:rootdevice", "upnp:rootdevice"),
            };
            foreach (UpnpType service in _services)
            {
                list.Add(($"{_udn}::{service}", service.ToString()));
                list.Add((service.ToString(), service.ToString()));
            }
            return list.ToImmutableArray();
        }
    }

    internal static string BuildNotify(string usn, string nt, string nts, Uri location, string server, int bootId, int maxAgeSeconds)
    {
        StringBuilder sb = new(512);
        _ = sb.Append("NOTIFY * HTTP/1.1\r\n");
        _ = sb.Append($"HOST: {Utils.MulticastEP}\r\n");
        _ = sb.Append($"CACHE-CONTROL: max-age={maxAgeSeconds}\r\n");
        _ = sb.Append($"LOCATION: {location}\r\n");
        _ = sb.Append($"SERVER: {server}\r\n");
        _ = sb.Append($"USN: {usn}\r\n");
        _ = sb.Append($"NT: {nt}\r\n");
        _ = sb.Append($"NTS: {nts}\r\n");
        _ = sb.Append($"BOOTID.UPNP.ORG: {bootId}\r\n");
        _ = sb.Append("\r\n");
        return sb.ToString();
    }

    internal static string BuildSearchResponse(string st, string usn, Uri location, string server, int maxAgeSeconds)
    {
        StringBuilder sb = new(256);
        _ = sb.Append("HTTP/1.1 200 OK\r\n");
        _ = sb.Append($"CACHE-CONTROL: max-age={maxAgeSeconds}\r\n");
        _ = sb.Append($"LOCATION: {location}\r\n");
        _ = sb.Append($"SERVER: {server}\r\n");
        _ = sb.Append($"USN: {usn}\r\n");
        _ = sb.Append($"ST: {st}\r\n");
        _ = sb.Append("\r\n");
        return sb.ToString();
    }
}
