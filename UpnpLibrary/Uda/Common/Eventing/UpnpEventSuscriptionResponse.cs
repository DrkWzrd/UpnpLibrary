using System.Net;

namespace UpnpLibrary.Uda.Common.Eventing;

public record UpnpEventSubscriptionResponse(HttpStatusCode StatusCode, string? ReasonPhrase, DateTimeOffset Date, string Server, string? SubscriptionIdentifier, TimeSpan? TimeOut, IReadOnlyCollection<string>? AcceptedStateVar);

