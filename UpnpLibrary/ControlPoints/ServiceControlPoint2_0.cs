using System.Collections.Immutable;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Mime;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Xml.Linq;
using UpnpLibrary.ControlPoints.Actions;
using UpnpLibrary.Uda.Common;
using UpnpLibrary.Uda.Common.Control.Actions;
using UpnpLibrary.Uda.Common.Control.Responses;
using UpnpLibrary.Uda.Common.Eventing;
using UpnpLibrary.Uda.Common.Scp;

namespace UpnpLibrary.ControlPoints;

internal class ServiceControlPoint2_0 : ServiceControlPointBase
{
    private static readonly ProductInfoHeaderValue UpnpProductInfoHeaderValue = new("UPnP", "2.0");
    private static readonly ProductInfoHeaderValue OSProductInfoHeaderValue;

    static ServiceControlPoint2_0()
    {
        OSPlatform OSPlatform = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                ? OSPlatform.Windows
                : RuntimeInformation.IsOSPlatform(OSPlatform.Linux)
                ? OSPlatform.Linux
                : RuntimeInformation.IsOSPlatform(OSPlatform.OSX)
                ? OSPlatform.OSX
                : RuntimeInformation.IsOSPlatform(OSPlatform.FreeBSD) ? OSPlatform.FreeBSD : throw new PlatformNotSupportedException();

        var osName = OSPlatform.ToString();
        var osVersion = Environment.OSVersion.Version.ToString(2);

        OSProductInfoHeaderValue = new ProductInfoHeaderValue(osName, osVersion);
    }

    public ServiceControlPoint2_0(UpnpService service, ServiceControlPointDefinition definition, string appName, string appVersion)
        : base(service, definition, appName, appVersion) { }

    public override async Task<ActionResponse> SendActionRequestAsync(IUdaActionBuilder action, CancellationToken token = default)
    {
        var act = action.GetAction(ServiceType);
        var queryName = act is QueryAction qa ? qa.VariableName : null;
        if (act.InArguments?.Values.Any(v => v is IPAddress a && a.AddressFamily != AddressFamily.InterNetwork && a.AddressFamily != AddressFamily.InterNetworkV6) ?? false)
            throw new InvalidDataException();
        var request = GetActionRequest(act, AppProductInfo);
        request.RequestUri = ControlUrl;
        var response = await Client.SendAsync(request, token);
        return await GetActionResponse(response, queryName, token);
    }

    public override async Task<IUpnpEventSubscription> SubscribeToEventsAsync(NetworkInterface localIpNIC, TimeSpan? requestedTimeout = null, IEnumerable<string>? requestedVariables = null, CancellationToken token = default)
    {
        if (EventUrl is null)
            throw new NotSupportedException("This service doesn't support eventing.");

        var subscription = new HttpUpnpEventSubscription(this, localIpNIC);
        var callbackUrl = await subscription.StartListeningAsync(token);

        var request = GetSubscriptionRequest(callbackUrl, requestedTimeout!.Value, AppProductInfo);
        request.RequestUri = EventUrl;

        var response = await Client.SendAsync(request, token);
        if (!response.IsSuccessStatusCode)
        {
            subscription.Dispose();
            throw new InvalidOperationException("Error subscribing to event.");
        }

        var subscriptionResponse = GetSubscriptionResponse(response, requestedVariables is not null);

        subscription.UpnpServerVersion = Utils.GetUpnpVersionFromServer(subscriptionResponse.Server);
        subscription.SubscriptionIdentifier = subscriptionResponse.SubscriptionIdentifier ?? throw new InvalidDataException("No subscription identifier found.");
        subscription.SetSubscriptionDuration(subscriptionResponse.TimeOut!.Value);
        return subscription;
    }

    internal override async Task<TimeSpan?> SendSubscriptionRenewalRequestAsync(HttpUpnpEventSubscription subscription, TimeSpan? requestedTimeout, CancellationToken token = default)
    {
        if (EventUrl is null)
            throw new NotSupportedException();

        var request = GetSubscriptionRenewalRequest(subscription.SubscriptionIdentifier ?? throw new InvalidOperationException("The event subscription is invalid."), requestedTimeout!.Value, AppProductInfo);
        request.RequestUri = EventUrl;
        var response = await Client.SendAsync(request, token);
        if (!response.IsSuccessStatusCode)
            return null;

        var subscriptionResponse = GetSubscriptionResponse(response, false);
        return subscriptionResponse.TimeOut!.Value;
    }

    internal override async Task<bool> SendUnsubscriptionRequestAsync(HttpUpnpEventSubscription subscription, CancellationToken token = default)
    {
        if (EventUrl is null)
            throw new NotSupportedException("This service doesn't support eventing.");

        var request = GetUnsubscriptionRequest(subscription.SubscriptionIdentifier ?? throw new InvalidOperationException("The event subscription is invalid."), AppProductInfo);
        request.RequestUri = EventUrl;
        var response = await Client.SendAsync(request, token);
        return response.IsSuccessStatusCode;
    }

    private static HttpRequestMessage GetActionRequest(UdaAction action, ProductInfoHeaderValue productInfo)
    {
        var request = new HttpRequestMessage
        {
            Method = HttpMethod.Post,
            Content = BuildContent(action)
        };
        request.Headers.Clear();
        AddUserAgent(request, productInfo);
        request.Headers.Add("SOAPACTION", $"\"{action.ServiceType}#{action.ActionName}\"");
        return request;
    }

    private static async Task<ActionResponse> GetActionResponse(HttpResponseMessage response, string? variableName, CancellationToken token = default)
    {
        var isError = response.StatusCode == HttpStatusCode.InternalServerError;
        var contentLength = response.Content.Headers.ContentLength;
        if (contentLength is null || contentLength == 0)
            throw new InvalidDataException();

        var date = response.Headers.Date ?? DateTimeOffset.Now;
        _ = response.Headers.GetValues("EXT");
        var server = response.Headers.Server.ToString() ?? throw new InvalidDataException("Server header not found.");
        var contentType = response.Content.Headers.ContentType;
        if (contentType is null || contentType.MediaType != MediaTypeNames.Text.Xml)
            throw new InvalidDataException("Content is non existent or has invalid mime type.");

        var stream = await response.Content.ReadAsStreamAsync(token);
        var xmlContent = await XDocument.LoadAsync(stream, LoadOptions.None, token);
        if (xmlContent is null || xmlContent.Root is null)
            throw new InvalidDataException();

        var content = GetActionResponseContent(xmlContent.Root, variableName, isError);
        return new ActionResponse(date, server, content);
    }

    private static HttpRequestMessage GetSubscriptionRequest(Uri callbackUrl, TimeSpan timeout, ProductInfoHeaderValue productInfo, IEnumerable<string>? requestedVariables = null)
    {
        var request = new HttpRequestMessage()
        {
            Method = new HttpMethod("SUBSCRIBE"),
        };
        request.Headers.Clear();
        AddUserAgent(request, productInfo);
        request.Headers.Add("CALLBACK", callbackUrl.ToString());
        request.Headers.Add("NT", "upnp:event");
        request.Headers.Add("TIMEOUT", $"Seconds-{(int)timeout.TotalSeconds}");
        if (requestedVariables is not null)
            request.Headers.Add("STATEVAR", string.Join(',', requestedVariables));
        return request;
    }

    private static HttpRequestMessage GetSubscriptionRenewalRequest(string subscriptionIdentifier, TimeSpan timeout, ProductInfoHeaderValue productInfo)
    {
        var request = new HttpRequestMessage()
        {
            Method = new HttpMethod("SUBSCRIBE"),
        };
        request.Headers.Clear();
        AddUserAgent(request, productInfo);
        request.Headers.Add("SID", subscriptionIdentifier);
        request.Headers.Add("TIMEOUT", $"Seconds-{(int)timeout.TotalSeconds}");
        return request;
    }

    private static UpnpEventSubscriptionResponse GetSubscriptionResponse(HttpResponseMessage response, bool stateVarCsvUsed)
    {
        var server = response.Headers.Server?.ToString() ?? throw new InvalidDataException("Server header not found.");
        var contentLength = response.Content.Headers.ContentLength;

        if (contentLength is not null && contentLength != 0)
            throw new InvalidDataException("Content found when not expected.");

        var date = response.Headers.Date ?? DateTimeOffset.Now;

        string? sid = null;
        TimeSpan? timeout = null;

        if (response.IsSuccessStatusCode)
        {
            sid = response.Headers.GetValues("SID").First().Trim();
            var timeoutValue = response.Headers.GetValues("TIMEOUT").First().Trim();
            timeout = TimeSpan.FromSeconds(ParseTimeoutSeconds(timeoutValue));
        }

        var acceptedStateVar = response.Headers.GetValues("ACCEPTED-STATEVAR");
        if (acceptedStateVar is null && stateVarCsvUsed)
            throw new InvalidDataException("Statevar header expected and not found.");

        var acceptedVarList = acceptedStateVar?.FirstOrDefault()?.Split(',')
                                  .Select(s => s.Trim())
                                  .ToImmutableList();

        return new UpnpEventSubscriptionResponse(response.StatusCode, response.ReasonPhrase, date, server, sid, timeout, acceptedVarList);
    }

    private static int ParseTimeoutSeconds(string timeoutValue)
    {
        const string secondsKeyword = "seconds";
        var index = timeoutValue.IndexOf(secondsKeyword, StringComparison.OrdinalIgnoreCase);

        if (index == -1)
            throw new InvalidDataException("Invalid TIMEOUT format.");

        var secondsPart = timeoutValue[(index + secondsKeyword.Length)..].Trim();
        return int.Parse(secondsPart);
    }

    private static HttpRequestMessage GetUnsubscriptionRequest(string subscriptionIdentifier, ProductInfoHeaderValue productInfo)
    {
        var request = new HttpRequestMessage()
        {
            Method = new HttpMethod("UNSUBSCRIBE"),
        };
        request.Headers.Clear();
        AddUserAgent(request, productInfo);
        request.Headers.Add("SID", subscriptionIdentifier);
        return request;
    }

    private static void AddUserAgent(HttpRequestMessage request, ProductInfoHeaderValue applicationInfo)
    {
        request.Headers.UserAgent.Clear();
        request.Headers.UserAgent.Add(OSProductInfoHeaderValue);
        request.Headers.UserAgent.Add(UpnpProductInfoHeaderValue);
        request.Headers.UserAgent.Add(applicationInfo);
    }
}
