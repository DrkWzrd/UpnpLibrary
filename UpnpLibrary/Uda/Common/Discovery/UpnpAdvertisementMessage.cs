namespace UpnpLibrary.Uda.Common.Discovery;

public record UpnpAdvertisementMessage(TimeSpan? CacheControlMaxAge, DateTimeOffset Received, Uri? Location, Target NotificationType, NotificationSubType NotificationSubType, string? Server, UniqueServiceName UniqueServiceName,
    int? BootId, int? ConfigId, int? NextBootId, ushort? SearchPort, Uri? SecureLocation)
{
    public Uri GetSafestLocation()
    {
        return NotificationSubType != NotificationSubType.ByeBye && Location is not null
            ? SecureLocation ?? Location
            : throw new InvalidOperationException();
    }
}
