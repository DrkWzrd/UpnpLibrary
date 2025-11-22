using System.Net;
using UpnpLibrary.Uda.Common;
using UpnpLibrary.Uda.Common.Discovery;

namespace UpnpLibrary;

public interface IUpnpSearchService : IDisposable
{
    event EventHandler<UpnpDevice>? DeviceExpired;
    event EventHandler<UpnpDevice>? DeviceFound;
    event EventHandler<UpnpDevice>? DeviceUpdated;
    event EventHandler<UpnpDevice>? DeviceByeBye;
    event EventHandler<UpnpService>? ServiceFound;

    Task<IReadOnlyCollection<UpnpDiscoveryResponse>> SendDiscoveryRequestAsync(string searchTarget = "ssdp:all", IPEndPoint? hostEP = null, TimeSpan maxDelay = default, CancellationToken token = default);

    Task StartDiscoveryAsync(CancellationToken token)
    {
        return StartDiscoveryAsync(Timeout.InfiniteTimeSpan, token);
    }

    Task StartDiscoveryAsync(TimeSpan searchDuration = default, CancellationToken token = default);
}
