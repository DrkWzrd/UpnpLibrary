using System.Diagnostics.CodeAnalysis;
using UpnpLibrary.Uda.Common.Eventing.Responses;

namespace UpnpLibrary;

public interface IUpnpEventNotificationListener : IDisposable
{

    Uri CallbackUrl { get; }

    string? SubscriptionIdentifier { get; }

    [MemberNotNullWhen(true, nameof(SubscriptionIdentifier))]
    bool IsListening { get; }

    event EventHandler<UpnpEventNotificationMessage>? NotificationReceived;

    Task StartListeningAsync(string suscriptionIdentifier, TimeSpan duration, CancellationToken token = default);
    Task RefreshListeningAsync(TimeSpan duration, CancellationToken token = default);
    Task StopListeningAsync();
}
