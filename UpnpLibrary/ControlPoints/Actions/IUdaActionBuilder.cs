using UpnpLibrary.Uda.Common;
using UpnpLibrary.Uda.Common.Control.Actions;

namespace UpnpLibrary.ControlPoints.Actions;

public interface IUdaActionBuilder
{
    UdaAction GetAction(UpnpType serviceType);
}
