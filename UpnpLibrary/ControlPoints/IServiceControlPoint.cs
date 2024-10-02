using System.Net.NetworkInformation;
using UpnpLibrary.ControlPoints.Actions;
using UpnpLibrary.Uda.Common;
using UpnpLibrary.Uda.Common.Control.Responses;
using UpnpLibrary.Uda.Common.Scp;

namespace UpnpLibrary.ControlPoints;

public interface IServiceControlPoint : IDisposable
{
    ServiceControlPointDefinition Definition { get; }

    Task<ActionResponse> SendActionRequestAsync(IUdaActionBuilder action, CancellationToken token = default);
    Task<IUpnpEventSubscription> SubscribeToEventsAsync(NetworkInterface localIpNIC, TimeSpan? timeout = null, IEnumerable<string>? requestedVariables = null, CancellationToken token = default);
}
