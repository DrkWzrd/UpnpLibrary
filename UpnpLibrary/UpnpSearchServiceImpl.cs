using Microsoft.Extensions.Caching.Memory;
using System.Buffers;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using UpnpLibrary.Uda;
using UpnpLibrary.Uda.Common;
using UpnpLibrary.Uda.Common.Discovery;
using UpnpLibrary.Uda.Common;

namespace UpnpLibrary;

internal class UpnpSearchServiceImpl : IUpnpSearchService
{
    private readonly UpnpDiscoveryMessages _mHelper;

    private readonly MemoryCache _deviceCache;
    private readonly MemoryCache _descriptionsCache;

    private readonly UpnpMessageQueueHandler<UpnpAdvertisementMessage> _aliveHandler;
    private readonly UpnpMessageQueueHandler<UpnpAdvertisementMessage> _byebyeHandler;
    private readonly UpnpMessageQueueHandler<UpnpAdvertisementMessage> _updateHandler;
    private readonly UpnpMessageQueueHandler<UpnpDiscoveryResponse> _searchHandler;

    private Task? _searchTask;
    private Task? _aliveTask;
    private Task? _byebyeTask;
    private Task? _updateTask;
    private bool disposedValue;

    public event EventHandler<UpnpDevice>? DeviceExpired;
    public event EventHandler<UpnpDevice>? DeviceFound;
    public event EventHandler<UpnpDevice>? DeviceUpdated;
    public event EventHandler<UpnpDevice>? DeviceByeBye;
    public event EventHandler<UpnpService>? ServiceFound;

    public UpnpSearchServiceImpl(UpnpDiscoveryMessages mHelper)
    {
        _mHelper = mHelper;
        var options = new MemoryCacheOptions() { };
        _deviceCache = new MemoryCache(options);
        _descriptionsCache = new MemoryCache(options);

        _aliveHandler = new(AliveHandling, () => _aliveTask = null, new QueueSet<UpnpAdvertisementMessage>(UpnpUniqueServiceNameComparer.Instance));
        _updateHandler = new(UpdateHandling, () => _updateTask = null, new QueueSet<UpnpAdvertisementMessage>(UpnpUniqueServiceNameComparer.Instance));
        _byebyeHandler = new(ByeByeHandling, () => _byebyeTask = null, new QueueSet<UpnpAdvertisementMessage>(UpnpUniqueServiceNameComparer.Instance));

        _searchHandler = new(SearchHandling, null, new QueueSet<UpnpDiscoveryResponse>(UpnpUniqueServiceNameComparer.Instance));
    }


    private Task ByeByeHandling(QueueSet<UpnpAdvertisementMessage> set, CancellationToken token = default)
    {
        while (set.TryDequeue(out var message))
        {
            var device = _deviceCache.Get<UpnpDevice>(message.UniqueServiceName.DeviceUuid);
            if (device is not null)
            {
                _deviceCache.Remove(message.UniqueServiceName.DeviceUuid);
                DeviceByeBye?.Invoke(this, device);
            }
        }
        return Task.CompletedTask;
    }


    private async Task AliveHandling(QueueSet<UpnpAdvertisementMessage> queue, CancellationToken token = default)
    {
        var deviceGroups = queue
            .Where(m => m.UniqueServiceName.Target.IsDevice)
            .GroupBy(m => m.UniqueServiceName.DeviceUuid)
            .ToList();

        var serviceMessages = queue
            .Where(m => m.UniqueServiceName.Target.IsService)
            .ToList();

        queue.Clear();

        foreach (var group in deviceGroups)
            await HandleAliveDeviceGroupMessages(group, token);

        foreach (var serviceMessage in serviceMessages)
            await HandleAliveServiceMessage(serviceMessage, token);
    }

    private async Task HandleAliveDeviceGroupMessages(IEnumerable<UpnpAdvertisementMessage> group, CancellationToken token = default)
    {
        var isRootDevice = group.Any(m => m.UniqueServiceName.IsRootDevice);
        var groupCount = group.Count();
        var advertisementMessage = group.First();

        var description = await GetUpnpDescriptionAsync(advertisementMessage, token);

        if (isRootDevice && groupCount == 3)
            CacheRootDevice(advertisementMessage, description);
        else if (groupCount == 2)
            CacheChildDevice(advertisementMessage, description);
        else
            throw new InvalidOperationException("Invalid message count for UPnP device.");
    }

    private async Task HandleAliveServiceMessage(UpnpAdvertisementMessage serviceMessage, CancellationToken token = default)
    {
        var description = await GetUpnpDescriptionAsync(serviceMessage, token);

        CacheDeviceIfMissing(serviceMessage, description);

        var deviceFound = _deviceCache.TryGetValue<UpnpDevice>(serviceMessage.UniqueServiceName.DeviceUuid, out var device);
        if (!deviceFound)
            throw new InvalidOperationException("Something went wrong trying to retrieve a device. Maybe has expired.");

        var service = device?.FindService(serviceMessage.NotificationType);

        if (service is null)
            throw new InvalidOperationException("UPnP service not found.");

        ServiceFound?.Invoke(this, service);
    }

    private async Task<UpnpDescription> GetUpnpDescriptionAsync(UpnpAdvertisementMessage message, CancellationToken token = default)
    {
        // Try to get the cached entry
        var cachedDescription = _descriptionsCache.Get<UpnpDescription>(message.GetSafestLocation());

        // If it exists, update the expiration and return it
        if (cachedDescription is not null)
        {
            _descriptionsCache.Set(message.GetSafestLocation(), cachedDescription, CreateCacheEntryOptions(message, false));
            return cachedDescription;
        }

        // Otherwise, create a new entry in the cache
        return await _descriptionsCache.GetOrCreateAsync(message.GetSafestLocation(), entry =>
        {
            entry.SlidingExpiration = message.CacheControlMaxAge;
            entry.Size = 1;
            return Utils.GetUpnpDescriptionAsync(message, token);
        }) ?? throw new InvalidOperationException("Upnp description cannot be reached and cached.");
    }

    private void CacheRootDevice(UpnpAdvertisementMessage message, UpnpDescription description)
    {
        if (_deviceCache.TryGetValue<UpnpDevice>(message.UniqueServiceName.DeviceUuid, out var device))
        {
            if (device is null)
                throw new InvalidOperationException("Null device cached.");
            _deviceCache.Set(message.UniqueServiceName.DeviceUuid, device, CreateCacheEntryOptions(message));
            return;
        }

        var cacheEntryOptions = CreateCacheEntryOptions(message);
        _deviceCache.Set(message.UniqueServiceName.DeviceUuid, device, cacheEntryOptions);
        DeviceFound?.Invoke(this, description.RootDevice);
    }

    private void CacheChildDevice(UpnpAdvertisementMessage message, UpnpDescription description)
    {
        if (_deviceCache.TryGetValue<UpnpDevice>(message.UniqueServiceName.DeviceUuid, out var existingDevice))
        {
            if (existingDevice is null)
                throw new InvalidOperationException("Null device cached.");
            _deviceCache.Set(message.UniqueServiceName.DeviceUuid, existingDevice, CreateCacheEntryOptions(message));
            return;
        }

        var newDevice = description.FindDevice(message.UniqueServiceName.DeviceUuid);
        if (newDevice == null) return;

        var cacheEntryOptions = CreateCacheEntryOptions(message);
        _deviceCache.Set(message.UniqueServiceName.DeviceUuid, newDevice, cacheEntryOptions);
        DeviceFound?.Invoke(this, newDevice);
    }

    private MemoryCacheEntryOptions CreateCacheEntryOptions(UpnpAdvertisementMessage message, bool isDevice = true)
    {
        var options = new MemoryCacheEntryOptions
        {
            Size = 1,
            SlidingExpiration = message.CacheControlMaxAge,
        };
        if (isDevice)
            options.RegisterPostEvictionCallback(DeviceCacheEntryEvicted);
        return options;
    }

    private void CacheDeviceIfMissing(UpnpAdvertisementMessage message, UpnpDescription description)
    {
        if (_deviceCache.TryGetValue(message.UniqueServiceName.DeviceUuid, out UpnpDevice? _))
            return;

        var device = description.FindDevice(message.UniqueServiceName.DeviceUuid)
            ?? throw new InvalidOperationException("UPnP device was not found.");

        var cacheEntryOptions = CreateCacheEntryOptions(message);
        _deviceCache.Set(message.UniqueServiceName.DeviceUuid, device, cacheEntryOptions);
        DeviceFound?.Invoke(this, device);
    }

    private void DeviceCacheEntryEvicted(object key, object? value, EvictionReason reason, object? state)
    {
        if (value is UpnpDevice device && reason == EvictionReason.Expired)
            DeviceExpired?.Invoke(this, device);
    }


    private async Task SearchHandling(QueueSet<UpnpDiscoveryResponse> queue, CancellationToken token = default)
    {
        while (queue.TryDequeue(out var dResponse))
        {
            var description = await _descriptionsCache.GetOrCreateAsync(dResponse.GetSafestLocation(),
                (entry) =>
                {
                    entry.SlidingExpiration = dResponse.CacheControlMaxAge;
                    entry.Size = 1;
                    return Utils.GetUpnpDescriptionAsync(dResponse, token);
                }) ?? throw new InvalidOperationException("Upnp description cannot be reached and cached.");

            if (!_deviceCache.TryGetValue(dResponse.UniqueServiceName.DeviceUuid, out UpnpDevice? device))
            {
                device = description.FindDevice(dResponse.UniqueServiceName.DeviceUuid);
                if (device is not null)
                {
                    var meco = new MemoryCacheEntryOptions()
                    {
                        Size = 1,
                        SlidingExpiration = dResponse.CacheControlMaxAge,
                    };
                    meco.RegisterPostEvictionCallback(DeviceCacheEntryEvicted);
                    _deviceCache.Set(dResponse.UniqueServiceName.DeviceUuid, device, meco);
                    DeviceFound?.Invoke(this, device);
                }
            }

            if (dResponse.SearchTarget.IsService && device is not null)
            {
                var service = device.FindService(dResponse.SearchTarget);

                if (service is not null)
                    ServiceFound?.Invoke(this, service);
            }
        }
    }


    private Task UpdateHandling(QueueSet<UpnpAdvertisementMessage> queue, CancellationToken token = default)
    {
        Console.WriteLine("Update handling is incomplete and is prone to failures.");
        foreach (var updateMessage in queue)
        {
            if (_deviceCache.TryGetValue<UpnpDevice>(updateMessage.UniqueServiceName.DeviceUuid, out var currentDevice) && currentDevice is not null)
            {
                DeviceUpdated?.Invoke(this, currentDevice);
            }
        }
        return Task.CompletedTask;
    }


    public async Task StartDiscoveryAsync(TimeSpan searchDuration = default, CancellationToken token = default)
    {
        var searchCTS = new CancellationTokenSource(searchDuration);
        var timerCTS = CancellationTokenSource.CreateLinkedTokenSource(token, searchCTS.Token);
        await StartMulticastListening(timerCTS?.Token ?? token);
    }

    private async Task StartMulticastListening(CancellationToken token = default)
    {
        var localAddress = NetworkInterface.GetAllNetworkInterfaces()
                .Where(ni => ni.OperationalStatus == OperationalStatus.Up)
                .Where(ni => ni.GetIPProperties().GatewayAddresses.Count != 0)
                .FirstOrDefault()?
                .GetIPProperties().UnicastAddresses.FirstOrDefault(ua => ua.Address.AddressFamily == AddressFamily.InterNetwork)?.Address
                ?? throw new InvalidOperationException();

        using var uClient = new UdpClient(new IPEndPoint(IPAddress.Any, 1900));
        uClient.Ttl = 2;
        uClient.JoinMulticastGroup(Utils.MulticastEndPoint.Address, localAddress);

        while (!token.IsCancellationRequested)
        {
            var advertiseResult = await uClient.ReceiveAsync(token);
            var discoveryMessage = Utils.ProcessUdpReceiveResult(advertiseResult);
            if (discoveryMessage is null || !discoveryMessage.IsAdvertisement)
                continue;

            if (discoveryMessage.Advertisement.NotificationSubType == NotificationSubType.Alive)
            {
                await _aliveHandler.WaitAsync(token);
                _aliveTask ??= _aliveHandler.ProcessQueue(TimeSpan.FromSeconds(1), token);
                _aliveHandler.TryAddMessage(discoveryMessage);
                _aliveHandler.Release();
            }
            else if (discoveryMessage.Advertisement.NotificationSubType == NotificationSubType.ByeBye)
            {
                await _byebyeHandler.WaitAsync(token);
                _byebyeTask ??= _byebyeHandler.ProcessQueue(TimeSpan.FromSeconds(1), token);
                _byebyeHandler.TryAddMessage(discoveryMessage);
                _byebyeHandler.Release();
            }
            else if (discoveryMessage.Advertisement.NotificationSubType == NotificationSubType.Update)
            {
                await _updateHandler.WaitAsync(token);
                _updateTask ??= _updateHandler.ProcessQueue(TimeSpan.FromSeconds(1), token);
                _updateHandler.TryAddMessage(discoveryMessage);
                _updateHandler.Release();
            }
        }
    }

    public async Task<IReadOnlyCollection<UpnpDiscoveryResponse>> SendDiscoveryRequestAsync(string searchTarget = "ssdp:all", IPEndPoint? hostEP = null, string? friendlyName = null, TimeSpan maxDelay = default,
        string? cpuuid = null, string? appName = null, string? appVersion = null, CancellationToken token = default)
    {
        var array = ArrayPool<byte>.Shared.Rent(1024);
        var responses = new HashSet<UpnpDiscoveryResponse>();
        try
        {
            var localAddress = NetworkInterface.GetAllNetworkInterfaces()
                .Where(ni => ni.OperationalStatus == OperationalStatus.Up)
                .Where(ni => ni.GetIPProperties().GatewayAddresses.Count != 0)
                .FirstOrDefault()?
                .GetIPProperties().UnicastAddresses.FirstOrDefault(ua => ua.Address.AddressFamily == AddressFamily.InterNetwork)?.Address
                ?? throw new InvalidOperationException();

            var localEP = new IPEndPoint(localAddress, 0);

            maxDelay = hostEP is null ? TimeSpan.FromSeconds(double.Clamp(maxDelay.TotalSeconds, 1, 5)) : TimeSpan.FromSeconds(1);
            var messageByteSize = _mHelper.WriteDiscoveryRequest(array, hostEP, searchTarget, friendlyName, maxDelay, cpuuid, appName, appVersion);

            using var uClient = new UdpClient(localEP);
            uClient.Ttl = 2;
            var bytesSent = await uClient.SendAsync(array.AsMemory()[..messageByteSize], hostEP ?? Utils.MulticastEndPoint, token);
            if (bytesSent == 0)
                throw new InvalidOperationException();

            maxDelay = hostEP is not null ? TimeSpan.FromSeconds(2) : TimeSpan.FromSeconds(double.Clamp(maxDelay.TotalSeconds, 1, 5));

            var listeningCTS = CancellationTokenSource.CreateLinkedTokenSource(token, new CancellationTokenSource(maxDelay).Token);
            await _searchHandler.WaitAsync(listeningCTS.Token);
            while (!listeningCTS.IsCancellationRequested)
            {
                try
                {
                    var searchResult = await uClient.ReceiveAsync(listeningCTS.Token);
                    var discoveryMessage = Utils.ProcessUdpReceiveResult(searchResult);
                    if (discoveryMessage is null || discoveryMessage.IsAdvertisement)
                        throw new InvalidDataException();
                    _searchTask ??= _searchHandler.ProcessQueue(maxDelay + TimeSpan.FromMilliseconds(100), token);
                    _searchHandler.TryAddMessage(discoveryMessage);
                    responses.Add(discoveryMessage);
                }
                catch (OperationCanceledException)
                {
                }
            }
            _searchHandler.Release();
            if (_searchTask is not null)
            {
                await _searchTask;
                _searchTask = null;
            }
            return responses;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(array);
        }
    }

    protected virtual void Dispose(bool disposing)
    {
        if (!disposedValue)
        {
            if (disposing)
            {
                _aliveHandler.Dispose();
                _byebyeHandler.Dispose();
                _updateHandler.Dispose();
                _searchHandler.Dispose();
                _deviceCache.Dispose();
            }
            disposedValue = true;
        }
    }

    ~UpnpSearchServiceImpl()
    {
        Dispose(disposing: false);
    }

    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }
}
