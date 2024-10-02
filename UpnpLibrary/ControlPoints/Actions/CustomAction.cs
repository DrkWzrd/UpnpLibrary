using UpnpLibrary.Uda.Common;
using UpnpLibrary.Uda.Common.Control.Actions;

namespace UpnpLibrary.ControlPoints.Actions;

public sealed class CustomAction : IUdaActionBuilder
{
    private readonly string _actionName;
    private readonly IReadOnlyDictionary<string, object>? _inArguments;

    public CustomAction(string actionName, IReadOnlyDictionary<string, object>? inArguments)
    {
        _actionName = actionName;
        _inArguments = inArguments;
    }

    UdaAction IUdaActionBuilder.GetAction(UpnpType serviceType)
    {
        return new UdaAction(serviceType.ToString(), _actionName, _inArguments);
    }

}
