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

    internal Task StartListeningAsync(string suscriptionIdentifier, TimeSpan duration, CancellationToken token = default);
    internal Task RefreshListeningAsync(TimeSpan duration, CancellationToken token = default);
    internal Task StopListeningAsync();
}
