namespace UpnpLibrary.Uda.Common.Eventing.Responses;

public record UpnpEventNotificationMessage(bool? IsMulticast, string? SuscriptionIdentifier, uint SuscriptionEventKey,
    UniqueServiceName? UniqueServiceNumber, string? ServiceId, string? EventLevel, int? BootId, IReadOnlyDictionary<string, string> PropertySet);

