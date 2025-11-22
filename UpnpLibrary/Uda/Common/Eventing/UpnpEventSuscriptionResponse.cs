using System.Collections.Immutable;
using System.Net;

namespace UpnpLibrary.Uda.Common.Eventing.Responses;

public record UpnpEventSuscriptionResponse(HttpStatusCode StatusCode, string? ReasonPhrase, DateTimeOffset Date, string Server, string? SuscriptionIdentifier, TimeSpan? TimeOut, ImmutableArray<string>? AcceptedStateVar);

