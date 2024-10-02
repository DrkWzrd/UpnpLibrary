namespace UpnpLibrary.Uda.Common.Control.Actions;

public record QueryAction(string ServiceType, string VariableName)
    : UdaAction(ServiceType, "QueryStateVariable", new Dictionary<string, object>() { { "varName", VariableName } });
