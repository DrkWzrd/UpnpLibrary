using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Mime;
using System.Net.Sockets;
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

    /// <summary>Creates a new subscription, or renews an existing one when its SID is supplied.
    /// Returns a null SID when a supplied SID does not correspond to a known, un-expired
    /// subscription of the same service.</summary>
    public (string? sid, TimeSpan timeout) Subscribe(UpnpType service, Uri callbackUrl, TimeSpan timeout, string? sid = null)
    {
        if (sid is not null)
        {
            if (TryRenew(sid, service, timeout))
                return (sid, timeout);
            return (null, timeout);
        }
        string newSid = $"uuid:{Guid.NewGuid():N}";
        _subscribers[newSid] = new Subscription(newSid, callbackUrl, service, DateTimeOffset.UtcNow + timeout);
        return (newSid, timeout);
    }

    /// <summary>Renews an existing subscription. Returns false when the SID is unknown, expired,
    /// or belongs to a different service.</summary>
    public bool TryRenew(string sid, UpnpType service, TimeSpan timeout)
    {
        if (_subscribers.TryGetValue(sid, out Subscription? existing) && existing.Service == service && !existing.IsExpired)
        {
            existing.Expires = DateTimeOffset.UtcNow + timeout;
            existing.ConsecutiveFailures = 0;
            return true;
        }
        return false;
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
                request.Content = new StringContent(BuildEventBody(values), Encoding.UTF8, MediaTypeNames.Text.Xml);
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

    /// <summary>
    /// UPnP 2.0 (2020 revision), section 4.1.1: a subscription request containing a delivery
    /// (CALLBACK) URL not on the same network segment as the fully qualified event
    /// subscription URL shall not be accepted. For private networks the segments are
    /// 10.0.0.0/8, 172.16.0.0/12 and 192.168.0.0/16; loopback and AutoIP (169.254/16)
    /// are treated as segments of their own. Hosts that are not IP literals (e.g. DNS
    /// names) cannot be verified and are accepted.
    /// </summary>
    internal static bool IsCallbackOnSameNetworkSegment(Uri subscriptionUrl, Uri callbackUrl)
    {
        if (!TryGetAddress(subscriptionUrl, out IPAddress? subscription))
            return true;
        if (!TryGetAddress(callbackUrl, out IPAddress? callback))
            return true;
        IPAddress sub = subscription.IsIPv4MappedToIPv6 ? subscription.MapToIPv4() : subscription;
        IPAddress cb = callback.IsIPv4MappedToIPv6 ? callback.MapToIPv4() : callback;
        if (sub.AddressFamily != cb.AddressFamily)
            return false;
        return sub.AddressFamily == AddressFamily.InterNetwork
            ? SameIpv4Segment(sub.GetAddressBytes(), cb.GetAddressBytes())
            : SameIpv6Segment(sub, cb);
    }

    private static bool TryGetAddress(Uri uri, [NotNullWhen(true)] out IPAddress? address)
        => IPAddress.TryParse(uri.IdnHost, out address);

    private static bool SameIpv4Segment(byte[] x, byte[] y)
    {
        if (x[0] == 127 && y[0] == 127)
            return true; // loopback
        if (x[0] == 169 && x[1] == 254 && y[0] == 169 && y[1] == 254)
            return true; // AutoIP
        if (x[0] == 10 && y[0] == 10)
            return true; // 10/8
        if (InRange172(x) && InRange172(y))
            return true; // 172.16/12
        if (x[0] == 192 && x[1] == 168 && y[0] == 192 && y[1] == 168)
            return true; // 192.168/16
        // Both public: the spec defines no public segments, so the check cannot reject.
        return IsPublic(x) && IsPublic(y);
    }

    private static bool SameIpv6Segment(IPAddress x, IPAddress y)
    {
        if (IPAddress.IsLoopback(x) && IPAddress.IsLoopback(y))
            return true;
        byte[] a = x.GetAddressBytes();
        byte[] b = y.GetAddressBytes();
        if (IsLinkLocal(a) && IsLinkLocal(b))
            return true; // fe80::/10
        if (IsUla(a) && IsUla(b))
            return true; // fc00::/7
        // Both global unicast: the spec defines no public segments, so the check cannot reject.
        return !IsUla(a) && !IsUla(b) && !IsLinkLocal(a) && !IsLinkLocal(b);
    }

    private static bool InRange172(byte[] x) => x[0] == 172 && (x[1] & 0xf0) == 0x10;

    private static bool IsPrivate(byte[] x) => x[0] == 10 || InRange172(x) || (x[0] == 192 && x[1] == 168);

    private static bool IsPublic(byte[] x) => x[0] != 127 && (x[0] != 169 || x[1] != 254) && !IsPrivate(x);

    private static bool IsLinkLocal(byte[] x) => x[0] == 0xfe && (x[1] & 0xc0) == 0x80;

    private static bool IsUla(byte[] x) => x[0] == 0xfc || x[0] == 0xfd;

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
