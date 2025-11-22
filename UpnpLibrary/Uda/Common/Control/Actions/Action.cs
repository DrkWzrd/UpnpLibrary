namespace UpnpLibrary.Uda.Common.Control.Actions;

public record Action(string ServiceType, string ActionName, IReadOnlyDictionary<string, object>? InArguments);
