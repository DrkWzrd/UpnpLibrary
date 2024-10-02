using UpnpLibrary.Uda.Common;

namespace UpnpLibrary.Uda.Common.Discovery;

public record UpnpDiscoveryResponse(TimeSpan CacheControlMaxAge, DateTimeOffset Date, Uri Location, string Server,
    Target SearchTarget, UniqueServiceName UniqueServiceName, Uri? SecureLocation, int? BootId, int? ConfigId, ushort? SearchPort)
{

    public Uri GetSafestLocation()
    {
        return SecureLocation ?? Location;
    }
}