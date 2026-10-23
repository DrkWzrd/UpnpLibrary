using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using UpnpLibrary.Uda.Common;

namespace UpnpLibrary.Server;

/// <summary>
/// Eventing server role: tracks SUBSCRIBE/UNSUBSCRIBE per service and pushes
/// NOTIFY events with an incrementing SEQ number and a TIMEOUT header to every
/// active subscriber. Subscriptions that fail repeatedly are pruned.
/// </summary>
public sealed class UpnpEventServer : IDisposable
{
    /// <summary>The default number of consecutive missed event deliveries after which a subscriber is dropped.</summary>
    public const int DefaultMaxConsecutiveFailures = 3;

    public sealed class Subscription
    {
        public Subscription(string sid, Uri callbackUrl, UpnpType service, DateTimeOffset expires)
        {
            Sid = sid;
            CallbackUrl = callbackUrl;
            Service = service;
            Expires = expires;
        }

        public string Sid { get; }

        public Uri CallbackUrl { get; }

        public UpnpType Service { get; }

        public DateTimeOffset Expires { get; internal set; }

        public bool IsExpired => Expires <= DateTimeOffset.UtcNow;

        internal int ConsecutiveFailures { get; set; }
    }

    private readonly UniqueDeviceName _udn;
    private readonly HttpClient _client;
    private readonly bool _ownsClient;
    private readonly ConcurrentDictionary<string, Subscription> _subscribers = new();
    private readonly Dictionary<UpnpType, uint> _sequenceNumbers = [];

    /// <summary>The number of consecutive missed event deliveries after which a subscriber is dropped.</summary>
    public int MaxConsecutiveFailures { get; }

    public UpnpEventServer(UniqueDeviceName udn, HttpClient? client = null, int maxConsecutiveFailures = DefaultMaxConsecutiveFailures)
    {
        if (maxConsecutiveFailures < 1)
            throw new ArgumentOutOfRangeException(nameof(maxConsecutiveFailures), "The pruning threshold must be at least 1.");
        _udn = udn;
        _ownsClient = client is null;
        _client = client ?? new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        MaxConsecutiveFailures = maxConsecutiveFailures;
    }

    /// <summary>Creates a new subscription, or renews an existing one when its SID is supplied.</summary>
    public (string sid, TimeSpan timeout) Subscribe(UpnpType service, Uri callbackUrl, TimeSpan timeout, string? sid = null)
    {
        if (sid is not null && _subscribers.TryGetValue(sid, out Subscription? existing) && existing.Service == service)
        {
            existing.Expires = DateTimeOffset.UtcNow + timeout;
            existing.ConsecutiveFailures = 0;
            return (sid, timeout);
        }
        string newSid = $"uuid:{Guid.NewGuid():N}";
        _subscribers[newSid] = new Subscription(newSid, callbackUrl, service, DateTimeOffset.UtcNow + timeout);
        return (newSid, timeout);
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

    internal bool TryGetSubscription(string sid, [NotNullWhen(true)] out Subscription? subscription)
        => _subscribers.TryGetValue(sid, out subscription);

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
                request.Headers.Add("TIMEOUT", $"second-{Math.Max(1, (int)Math.Round((sub.Expires - DateTimeOffset.UtcNow).TotalSeconds, MidpointRounding.AwayFromZero))}");
                request.Content = new StringContent(BuildEventBody(values), Encoding.UTF8, "text/xml");
                using HttpResponseMessage response = await _client.SendAsync(request, token);
                if (response.IsSuccessStatusCode)
                {
                    sent++;
                    sub.ConsecutiveFailures = 0;
                }
                else
                {
                    sub.ConsecutiveFailures++;
                }
            }
            catch
            {
                sub.ConsecutiveFailures++;
            }
            if (sub.ConsecutiveFailures >= MaxConsecutiveFailures)
                _subscribers.TryRemove(sub.Sid, out _);
        }
        foreach (Subscription sub in expired)
            _subscribers.TryRemove(sub.Sid, out _);
        return sent;
    }

    internal static string BuildEventBody(IReadOnlyDictionary<string, string> values)
    {
        StringBuilder sb = new(256);
        _ = sb.Append("<?xml version=\"1.0\"?><E:propertyset xmlns:E=\"urn:schemas-upnp-org:event-1-0\">");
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
