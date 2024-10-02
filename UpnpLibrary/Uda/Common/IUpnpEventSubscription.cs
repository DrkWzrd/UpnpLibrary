using UpnpLibrary.Uda.Common.Eventing;

namespace UpnpLibrary.Uda.Common;

public interface IUpnpEventSubscription : IDisposable
{

    //[MemberNotNullWhen(true, nameof(SubscriptionIdentifier))]
    //internal bool IsListening { get; }
    //internal Uri CallbackUrl { get; }
    //internal string? SubscriptionIdentifier { get; }

    event EventHandler<UpnpEventNotificationResponse>? NotificationReceived;

    Task<TimeSpan?> RenewSubscriptionAsync(TimeSpan duration, CancellationToken cancellationToken = default);
    Task UnsubscribeAsync(CancellationToken cancellationToken = default);
}
