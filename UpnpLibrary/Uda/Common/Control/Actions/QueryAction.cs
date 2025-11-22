namespace UpnpLibrary.Uda.Common.Control.Actions;

public record QueryAction(string ServiceType, string VariableName) : Action(ServiceType, "QueryStateVariable", new Dictionary<string, object>() { { "varName", VariableName } });
