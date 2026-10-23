using System.Collections.Concurrent;
using System.Text;
using UpnpLibrary.Uda.Common;

namespace UpnpLibrary.Server;

/// <summary>
/// Eventing server role: tracks SUBSCRIBE/UNSUBSCRIBE per service and pushes
/// NOTIFY events with an incrementing SEQ number to every active subscriber.
/// </summary>
public sealed class UpnpEventServer : IDisposable
{
    private readonly UniqueDeviceName _udn;
    private readonly HttpClient _client;
    private readonly bool _ownsClient;
    private readonly ConcurrentDictionary<string, Subscription> _subscribers = new();
    private readonly Dictionary<UpnpType, uint> _sequenceNumbers = new();

    public sealed record Subscription(string Sid, Uri CallbackUrl, UpnpType Service, DateTimeOffset Expires)
    {
        public bool IsExpired => Expires <= DateTimeOffset.UtcNow;
    }

    public UpnpEventServer(UniqueDeviceName udn, HttpClient? client = null)
    {
        _udn = udn;
        _ownsClient = client is null;
        _client = client ?? new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
    }

    public (string sid, TimeSpan timeout) Subscribe(UpnpType service, Uri callbackUrl, TimeSpan timeout)
    {
        string sid = $"uuid:{Guid.NewGuid():N}";
        _subscribers[sid] = new Subscription(sid, callbackUrl, service, DateTimeOffset.UtcNow + timeout);
        return (sid, timeout);
    }

    public bool Unsubscribe(string sid)
    {
        return _subscribers.TryRemove(sid, out _);
    }

    public int SubscriberCount(UpnpType service)
    {
        int count = 0;
        foreach (KeyValuePair<string, Subscription> kvp in _subscribers)
        {
            if (kvp.Value.Service == service && !kvp.Value.IsExpired)
                count++;
        }
        return count;
    }

    /// <summary>Sends a NOTIFY event to every active subscriber of the service. Returns the number of deliveries that succeeded.</summary>
    public async Task<int> SendEventAsync(UpnpType service, IReadOnlyDictionary<string, string> values, CancellationToken token = default)
    {
        uint seq;
        lock (_sequenceNumbers)
        {
            _sequenceNumbers.TryGetValue(service, out seq);
            seq++;
            _sequenceNumbers[service] = seq;
        }

        int sent = 0;
        var expired = new List<Subscription>();
        foreach (KeyValuePair<string, Subscription> kvp in _subscribers)
        {
            Subscription sub = kvp.Value;
            if (sub.Service != service)
                continue;
            if (sub.IsExpired)
            {
                expired.Add(sub);
                continue;
            }
            try
            {
                HttpRequestMessage request = new(HttpMethod.Post, sub.CallbackUrl);
                request.Headers.Add("NT", "upnp:event");
                request.Headers.Add("NTS", $"{_udn.Uuid}:notify");
                request.Headers.Add("USN", $"{_udn}::{service}");
                request.Headers.Add("SEQ", seq.ToString());
                request.Headers.Add("SID", sub.Sid);
                request.Content = new StringContent(BuildEventBody(values), Encoding.UTF8, "text/xml");
                using HttpResponseMessage response = await _client.SendAsync(request, token);
                if (response.IsSuccessStatusCode)
                    sent++;
            }
            catch
            {
                // Unreachable subscriber: keep the subscription (it may be transient).
            }
        }
        foreach (Subscription sub in expired)
            _subscribers.TryRemove(sub.Sid, out _);
        return sent;
    }

    internal static string BuildEventBody(IReadOnlyDictionary<string, string> values)
    {
        StringBuilder sb = new(256);
        _ = sb.Append("<?xml version=\"1.0\"?><E:propertyset xmlns:E=\"urn:upnp-org:event-1-0\">");
        foreach (KeyValuePair<string, string> kvp in values)
        {
            _ = sb.Append($"<E:event><E:val>{XmlEscape(kvp.Value)}</E:val><E:propname>{XmlEscape(kvp.Key)}</E:propname></E:event>");
        }
        _ = sb.Append("</E:propertyset>");
        return sb.ToString();
    }

    private static string XmlEscape(string s)
    {
        return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
    }

    public void Dispose()
    {
        if (_ownsClient)
            _client.Dispose();
    }
}
