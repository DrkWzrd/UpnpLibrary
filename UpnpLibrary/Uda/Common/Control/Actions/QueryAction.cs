namespace UpnpLibrary.Uda.Common.Control.Actions;

public sealed record QueryAction(string ServiceType, string VariableName)
    : Action(ServiceType, "QueryStateVariable", new Dictionary<string, object>() { { "varName", VariableName } });
