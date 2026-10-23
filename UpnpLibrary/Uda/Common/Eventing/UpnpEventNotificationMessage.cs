namespace UpnpLibrary.Uda.Common.Eventing;

public record UpnpEventNotificationMessage(bool? IsMulticast, string? SuscriptionIdentifier, uint SuscriptionEventKey,
    UniqueServiceName? UniqueServiceNumber, string? ServiceId, string? EventLevel, int? BootId, IReadOnlyDictionary<string, string> PropertySet);

