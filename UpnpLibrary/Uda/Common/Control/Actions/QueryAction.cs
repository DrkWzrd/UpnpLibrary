namespace UpnpLibrary.Uda.Common.Control.Actions;

public sealed record QueryAction(string ServiceType, string VariableName)
    : UdaAction(ServiceType, "QueryStateVariable", new Dictionary<string, object>() { { "varName", VariableName } });
