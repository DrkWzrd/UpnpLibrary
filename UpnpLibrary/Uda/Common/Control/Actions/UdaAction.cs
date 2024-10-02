namespace UpnpLibrary.Uda.Common.Control.Actions;

public record UdaAction(string ServiceType, string ActionName, IReadOnlyDictionary<string, object>? InArguments);
