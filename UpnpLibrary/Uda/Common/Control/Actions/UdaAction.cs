using UpnpLibrary.ControlPoints.Actions;
using UpnpLibrary.Uda.Common;

namespace UpnpLibrary.Uda.Common.Control.Actions;

public record UdaAction(string ServiceType, string ActionName, IReadOnlyDictionary<string, object>? InArguments) : IAction
{
    public virtual UdaAction GetAction(UpnpType serviceType)
        => new(serviceType.ToString(), ActionName, InArguments);
}
