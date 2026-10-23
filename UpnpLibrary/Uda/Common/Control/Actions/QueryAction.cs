namespace UpnpLibrary.Uda.Common.Control.Actions;

public sealed record QueryAction(string ServiceType, string VariableName)
    : UdaAction(ServiceType, "QueryStateVariable", new Dictionary<string, object>() { { "varName", VariableName } })
{
    // Preserve the QueryAction type through GetAction so the control point
    // can recognize query responses.
    public override UdaAction GetAction(UpnpType serviceType)
        => new QueryAction(serviceType.ToString(), VariableName);
}
