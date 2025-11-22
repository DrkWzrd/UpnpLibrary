using UpnpLibrary.ControlPoints.Actions;
using UpnpLibrary.Uda.Common;
using UpnpLibrary.Uda.Common.Control.Responses;
using UpnpLibrary.Uda.Common.Eventing.Responses;
using UpnpLibrary.Uda.Common.SCP;

namespace UpnpLibrary.ControlPoints;

public interface IServiceControlPoint : IDisposable
{
    ServiceControlPointDefinition Definition { get; }
    UpnpType ServiceType { get; }

    Task<ActionResponse> SendActionRequestAsync(IAction action, CancellationToken token = default);

    Task<UpnpEventSuscriptionResponse> SendSubscriptionRequestAsync
        (IUpnpEventNotificationListener listener, TimeSpan timeout, IEnumerable<string>? requestedVariables = null, CancellationToken token = default);

    Task<UpnpEventSuscriptionResponse> SendSubscriptionRenewalRequestAsync
        (IUpnpEventNotificationListener listener, TimeSpan timeout, CancellationToken token = default);

    Task<bool> SendUnsubscriptionRequestAsync(IUpnpEventNotificationListener listener, CancellationToken token = default);
}