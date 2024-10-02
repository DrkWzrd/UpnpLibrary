namespace UpnpLibrary.Uda.Common.Eventing;

public record UpnpEventNotificationResponse(bool? IsMulticast, string? SubscriptionIdentifier, uint SubscriptionEventKey,
    UniqueServiceName? UniqueServiceNumber, string? ServiceId, string? EventLevel, int? BootId, IReadOnlyDictionary<string, string> PropertySet);

