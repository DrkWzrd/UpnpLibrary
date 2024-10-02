using System.Net;
using System.Net.Mime;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Xml.Linq;
using UpnpLibrary.ControlPoints.Actions;
using UpnpLibrary.Uda.Common;
using UpnpLibrary.Uda.Common.Control.Actions;
using UpnpLibrary.Uda.Common.Control.Responses;
using UpnpLibrary.Uda.Common.Eventing;
using UpnpLibrary.Uda.Common.Scp;

namespace UpnpLibrary.ControlPoints;

internal class ServiceControlPoint1_0 : ServiceControlPointBase
{
    public ServiceControlPoint1_0(UpnpService service, ServiceControlPointDefinition definition, string appName, string appVersion)
        : base(service, definition, appName, appVersion) { }

    public override async Task<ActionResponse> SendActionRequestAsync(IUdaActionBuilder action, CancellationToken token = default)
    {
        var act = action.GetAction(ServiceType);
        var queryName = act is QueryAction qa ? qa.VariableName : null;
        if (act.InArguments?.Values.Any(v => v is IPAddress a && a.AddressFamily != AddressFamily.InterNetwork) ?? false)
        {
            throw new InvalidDataException();
        }
        var request = GetActionRequest(act);
        request.RequestUri = ControlUrl;
        var response = await Client.SendAsync(request, token);
        if (response.StatusCode == HttpStatusCode.MethodNotAllowed)
        {
            var secondRequest = GetSecondHttpRequest(act, request);
            secondRequest.RequestUri = ControlUrl;
            response = await Client.SendAsync(secondRequest, token);
        }
        return await GetActionResponse(response, queryName, token);
    }

    public override async Task<IUpnpEventSubscription> SubscribeToEventsAsync(NetworkInterface localIpNIC, TimeSpan? requestedTimeout = null, IEnumerable<string>? requestedVariables = null, CancellationToken token = default)
    {
        if (EventUrl is null)
            throw new NotSupportedException("This service doesn't support eventing.");

        var subscription = new HttpUpnpEventSubscription(this, localIpNIC);
        var callbackUrl = await subscription.StartListeningAsync(token);

        var request = GetSubscriptionRequest(callbackUrl, requestedTimeout);
        request.RequestUri = EventUrl;

        var response = await Client.SendAsync(request, token);
        if (!response.IsSuccessStatusCode)
        {
            subscription.Dispose();
            throw new InvalidOperationException("Error subscribing to event.");
        }

        var subscriptionResponse = GetSubscriptionResponse(response);

        subscription.UpnpServerVersion = Utils.GetUpnpVersionFromServer(subscriptionResponse.Server);
        subscription.SubscriptionIdentifier = subscriptionResponse.SubscriptionIdentifier ?? throw new InvalidDataException("No subscription identifier found.");
        subscription.SetSubscriptionDuration(subscriptionResponse.TimeOut!.Value);
        return subscription;
    }

    internal override async Task<TimeSpan?> SendSubscriptionRenewalRequestAsync(HttpUpnpEventSubscription subscription, TimeSpan? requestedTimeout, CancellationToken token = default)
    {
        if (EventUrl is null)
            throw new NotSupportedException();

        var request = GetSubscriptionRenewalRequest(subscription.SubscriptionIdentifier ?? throw new InvalidOperationException("The event subscription is invalid."), requestedTimeout);
        request.RequestUri = EventUrl;
        var response = await Client.SendAsync(request, token);
        if (!response.IsSuccessStatusCode)
            return null;

        var subscriptionResponse = GetSubscriptionResponse(response);
        return subscriptionResponse.TimeOut!.Value;
    }

    internal override async Task<bool> SendUnsubscriptionRequestAsync(HttpUpnpEventSubscription subscription, CancellationToken token = default)
    {
        if (EventUrl is null)
            throw new NotSupportedException("This service doesn't support eventing.");

        var request = GetUnsubscriptionRequest(subscription.SubscriptionIdentifier ?? throw new InvalidOperationException("The event subscription is invalid."));
        request.RequestUri = EventUrl;
        var response = await Client.SendAsync(request, token);
        return response.IsSuccessStatusCode;
    }

    private static HttpRequestMessage GetActionRequest(UdaAction action)
    {
        var request = new HttpRequestMessage
        {
            Method = HttpMethod.Post,
            Content = BuildContent(action)
        };
        request.Headers.Clear();
        request.Headers.Add("SOAPACTION", $"\"{action.ServiceType}#{action.ActionName}\"");
        return request;
    }

    private static async Task<ActionResponse> GetActionResponse(HttpResponseMessage response, string? variableName = null, CancellationToken token = default)
    {
        var isError = response.StatusCode == HttpStatusCode.InternalServerError;
        var contentLength = response.Content.Headers.ContentLength;
        if (contentLength is null || contentLength == 0)
            throw new InvalidDataException();

        var date = response.Headers.Date ?? DateTimeOffset.Now;
        _ = response.Headers.GetValues("EXT");
        var server = response.Headers.Server.ToString() ?? throw new InvalidDataException();

        var contentType = response.Content.Headers.ContentType;
        if (contentType is null || contentType.MediaType != MediaTypeNames.Text.Xml || contentType.CharSet != "\"utf-8\"")
            throw new InvalidDataException();

        var stream = await response.Content.ReadAsStreamAsync(token);
        var xmlContent = await XDocument.LoadAsync(stream, LoadOptions.None, token);
        if (xmlContent is null || xmlContent.Root is null)
            throw new InvalidDataException();

        var content = GetActionResponseContent(xmlContent.Root, variableName, isError);
        return new ActionResponse(date, server, content);
    }

    private static HttpRequestMessage GetSubscriptionRequest(Uri callbackUrl, TimeSpan? timeout)
    {
        var request = new HttpRequestMessage()
        {
            Method = new HttpMethod("SUBSCRIBE"),
        };
        request.Headers.Clear();
        request.Headers.Add("CALLBACK", callbackUrl.ToString());
        request.Headers.Add("NT", "upnp:event");

        request.Headers.Add("TIMEOUT", timeout is null || timeout.Value == Timeout.InfiniteTimeSpan ? "Seconds-Infinite" : $"Seconds-{(int)timeout.Value.TotalSeconds}");

        return request;
    }

    private static HttpRequestMessage GetSubscriptionRenewalRequest(string subscriptionIdentifier, TimeSpan? timeout)
    {
        var request = new HttpRequestMessage()
        {
            Method = new HttpMethod("SUBSCRIBE"),
        };
        request.Headers.Clear();
        request.Headers.Add("SID", subscriptionIdentifier);
        request.Headers.Add("TIMEOUT", timeout is null || timeout.Value == Timeout.InfiniteTimeSpan ? "Seconds-Infinite" : $"Seconds-{(int)timeout.Value.TotalSeconds}");

        return request;
    }

    private static UpnpEventSubscriptionResponse GetSubscriptionResponse(HttpResponseMessage response)
    {
        if (!response.Headers.Contains("EXT"))
            throw new InvalidDataException("EXT header not found.");

        var server = response.Headers.Server?.ToString() ?? throw new InvalidDataException("Server header not found.");
        var date = response.Headers.Date ?? DateTimeOffset.Now;

        string? sid = null;
        TimeSpan? timeout = null;

        if (response.IsSuccessStatusCode)
        {
            sid = response.Headers.GetValues("SID").First().Trim();
            var timeoutValue = response.Headers.GetValues("TIMEOUT").First().Trim();
            timeout = ParseTimeout(timeoutValue);
        }

        return new UpnpEventSubscriptionResponse(response.StatusCode, response.ReasonPhrase, date, server, sid, timeout, null);
    }

    private static TimeSpan ParseTimeout(string timeoutValue)
    {
        const string secondsKeyword = "seconds";
        var index = timeoutValue.IndexOf(secondsKeyword, StringComparison.OrdinalIgnoreCase);

        if (index == -1)
            throw new InvalidDataException("Invalid TIMEOUT format.");

        var secondsPart = timeoutValue[(index + secondsKeyword.Length)..].Trim();

        return secondsPart.Equals("infinite", StringComparison.OrdinalIgnoreCase)
            ? Timeout.InfiniteTimeSpan
            : TimeSpan.FromSeconds(int.Parse(secondsPart));
    }

    private static HttpRequestMessage GetUnsubscriptionRequest(string subscriptionIdentifier)
    {
        var request = new HttpRequestMessage()
        {
            Method = new HttpMethod("UNSUBSCRIBE"),
        };
        request.Headers.Clear();
        request.Headers.Add("SID", subscriptionIdentifier);
        return request;
    }

    private static HttpRequestMessage GetSecondHttpRequest(Uda.Common.Control.Actions.UdaAction action, HttpRequestMessage actionRequest)
    {
        var request = new HttpRequestMessage
        {
            Method = new HttpMethod("M-POST"),
            Content = actionRequest.Content,
        };
        request.Headers.Clear();
        request.Headers.Add("MAN", @"""http://schemas.xmlsoap.org/soap/envelope/""; ns=01");
        request.Headers.Add("01-SOAPACTION", $"\"{action.ServiceType}#{action.ActionName}\"");
        return request;
    }
}
