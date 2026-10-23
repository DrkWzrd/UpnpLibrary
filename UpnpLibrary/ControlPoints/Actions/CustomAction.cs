using UpnpLibrary.Uda.Common;

namespace UpnpLibrary.ControlPoints.Actions;

public sealed class CustomAction : IAction
{
    private readonly string _actionName;
    private readonly IReadOnlyDictionary<string, object>? _inArguments;

    public CustomAction(string actionName, IReadOnlyDictionary<string, object>? inArguments)
    {
        _actionName = actionName;
        _inArguments = inArguments;
    }

    Uda.Common.Control.Actions.UdaAction IAction.GetAction(UpnpType serviceType)
    {
        return new Uda.Common.Control.Actions.UdaAction(serviceType.ToString(), _actionName, _inArguments);
    }

}
