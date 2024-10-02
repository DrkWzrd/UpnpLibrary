using System.Diagnostics.CodeAnalysis;
using UpnpLibrary.Uda.Common;

namespace UpnpLibrary.Uda.Common.Discovery;

public record UpnpDiscoveryMessage
{
    public UpnpDiscoveryResponse? Response { get; }
    public UpnpAdvertisementMessage? Advertisement { get; }

    [MemberNotNullWhen(true, nameof(Advertisement))]
    [MemberNotNullWhen(false, nameof(Response))]
    public bool IsAdvertisement { get; }

    public UpnpDiscoveryMessage(UpnpDiscoveryResponse response)
    {
        Response = response;
    }

    public UpnpDiscoveryMessage(UpnpAdvertisementMessage advertisement)
    {
        Advertisement = advertisement;
        IsAdvertisement = true;
    }

    public virtual bool Equals(UpnpDiscoveryMessage? message)
    {
        return message is not null
            && UniqueServiceName == message.UniqueServiceName;
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(UniqueServiceName);
    }

    public bool HasExpired => DateTimeOffset.Now > (IsAdvertisement ? Advertisement.Received : Response.Date) + CacheControlMaxAge;

    public TimeSpan? CacheControlMaxAge { get => IsAdvertisement ? Advertisement.CacheControlMaxAge : Response.CacheControlMaxAge; }
    public Uri? Location { get => IsAdvertisement ? Advertisement.Location : Response.Location; }
    public Target Target { get => IsAdvertisement ? Advertisement.NotificationType : Response.SearchTarget; }
    public NotificationSubType NotificationSubType { get => IsAdvertisement ? Advertisement.NotificationSubType : throw new InvalidOperationException(); }
    public string? Server { get => IsAdvertisement ? Advertisement.Server : Response.Server; }
    public UniqueServiceName UniqueServiceName { get => IsAdvertisement ? Advertisement.UniqueServiceName : Response.UniqueServiceName; }
    public int? BootId { get => IsAdvertisement ? Advertisement.BootId : Response.BootId; }
    public int? ConfigId { get => IsAdvertisement ? Advertisement.ConfigId : Response.ConfigId; }
    public int? NextBootId { get => IsAdvertisement ? Advertisement.NextBootId : throw new InvalidOperationException(); }
    public ushort? SearchPort { get => IsAdvertisement ? Advertisement.SearchPort : Response.SearchPort; }
    public Uri? SecureLocation { get => IsAdvertisement ? Advertisement.SecureLocation : Response.SecureLocation; }

    public Uri GetSafestLocation()
    {
        return IsAdvertisement ? Advertisement.GetSafestLocation() : Response.GetSafestLocation();
    }

    public override string ToString()
    {
        return IsAdvertisement ? Advertisement.ToString() : Response.ToString();
    }

    public static implicit operator UpnpAdvertisementMessage(UpnpDiscoveryMessage message)
    {
        return message.Advertisement ?? throw new InvalidCastException();
    }
    public static implicit operator UpnpDiscoveryResponse(UpnpDiscoveryMessage message)
    {
        return message.Response ?? throw new InvalidCastException();
    }
    public static implicit operator UpnpDiscoveryMessage(UpnpAdvertisementMessage advert)
    {
        return new UpnpDiscoveryMessage(advert);
    }
    public static implicit operator UpnpDiscoveryMessage(UpnpDiscoveryResponse response)
    {
        return new UpnpDiscoveryMessage(response);
    }

}
