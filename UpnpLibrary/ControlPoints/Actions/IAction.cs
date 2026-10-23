using UpnpLibrary.Uda.Common;

namespace UpnpLibrary.ControlPoints.Actions;

public interface IAction
{
    Uda.Common.Control.Actions.UdaAction GetAction(UpnpType serviceType);
}
