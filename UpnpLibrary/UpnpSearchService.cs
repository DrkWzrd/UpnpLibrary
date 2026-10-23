using Microsoft.Extensions.Caching.Memory;
using System.Buffers;
using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading.Channels;
using UpnpLibrary.Uda;
using UpnpLibrary.Uda.Common;
using UpnpLibrary.Uda.Common.Discovery;

namespace UpnpLibrary;

public class UpnpSearchService : IUpnpSearchService, IAsyncDisposable
{
    private readonly UpnpDiscoveryMessageBuilder _mHelper;

    private readonly MemoryCache _deviceCache;
    private readonly MemoryCache _descriptionsCache;
    private readonly MemoryCacheDictionaryWrapper<UniqueDeviceName, UpnpDevice> _cacheWrapper;

    private readonly ConcurrentDictionary<UniqueDeviceName, int> _bootIds = new();

    private readonly Channel<UpnpDiscoveryMessage> _incomingChannel;
    private readonly Task _processingLoopTask;
    private readonly CancellationTokenSource _shutdownCts = new();
    private readonly SemaphoreSlim _httpDownloadSemaphore = new(10);

    private bool _isDisposed;

    public IReadOnlyDictionary<UniqueDeviceName, UpnpDevice> ListedDevices => _cacheWrapper;

    public event EventHandler<UpnpDevice>? DeviceExpired;
    public event EventHandler<UpnpDevice>? DeviceFound;
    public event EventHandler<UpnpDevice>? DeviceUpdated;
    public event EventHandler<UpnpDevice>? DeviceByeBye;
    public event EventHandler<UpnpService>? ServiceFound;
    public event EventHandler<Exception>? ExceptionOccurred;

    public UpnpSearchService() : this(new Upnp1_0DiscoveryMessageBuilder()) { }
    public UpnpSearchService(string appName, string appVersion) : this(new Upnp1_1DiscoveryMessageBuilder(appName, appVersion)) { }
    public UpnpSearchService(string appName, string appVersion, string friendlyName, Guid? cpuuid) : this(new Upnp2_0DiscoveryMessageBuilder(appName, appVersion, friendlyName, cpuuid)) { }

    private UpnpSearchService(UpnpDiscoveryMessageBuilder mHelper)
    {
        _mHelper = mHelper;
        MemoryCacheOptions options = new();
        _deviceCache = new MemoryCache(options);
        _descriptionsCache = new MemoryCache(options);
        _cacheWrapper = new MemoryCacheDictionaryWrapper<UniqueDeviceName, UpnpDevice>(_deviceCache);

        _incomingChannel = Channel.CreateBounded<UpnpDiscoveryMessage>(new BoundedChannelOptions(1000)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true,
            SingleWriter = false
        });

        _processingLoopTask = Task.Run(() => ProcessChannelLoopAsync(_shutdownCts.Token));
    }

    private async Task ProcessChannelLoopAsync(CancellationToken token)
    {
        try
        {
            while (await _incomingChannel.Reader.WaitToReadAsync(token))
            {
                List<UpnpDiscoveryMessage> batch = [];
                while (_incomingChannel.Reader.TryRead(out UpnpDiscoveryMessage? msg))
                {
                    batch.Add(msg);
                }

                if (batch.Count == 0) continue;

                await ProcessBatchAsync(batch, token);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            SafeInvoke(ExceptionOccurred, ex);
        }
    }

    private async Task ProcessBatchAsync(List<UpnpDiscoveryMessage> messages, CancellationToken token)
    {
        List<UpnpAdvertisementMessage> advertisements =
            [
                .. messages
                .Where(m => m.IsAdvertisement)
                .Select(m => m.Advertisement)
                .Cast<UpnpAdvertisementMessage>()
            ];

        if (advertisements.Count > 0)
        {
            IEnumerable<IGrouping<UniqueDeviceName?, UpnpAdvertisementMessage>> deviceGroups = advertisements
                .Where(m => m?.UniqueServiceName.Target.IsDevice ?? false)
                .GroupBy(m => m?.UniqueServiceName.DeviceUuid);

            foreach (IGrouping<UniqueDeviceName?, UpnpAdvertisementMessage> group in deviceGroups)
            {
                UpnpAdvertisementMessage msg = group.FirstOrDefault(m => m.Location is not null) ?? group.First();

                if (msg.NotificationSubType == NotificationSubType.ByeBye)
                {
                    ProcessByeBye(msg.UniqueServiceName.DeviceUuid);
                }
                else // Alive or Update
                {
                    bool isUpdate = msg.NotificationSubType == NotificationSubType.Update;
                    await ProcessFoundDeviceAsync(
                        msg.UniqueServiceName.DeviceUuid,
                        msg.GetSafestLocation(),
                        msg.CacheControlMaxAge,
                        msg.BootId,
                        msg,
                        token,
                        isUpdateOp: isUpdate
                    );
                }
            }

            foreach (UpnpAdvertisementMessage sMsg in advertisements.Where(m => m?.UniqueServiceName.Target.IsService ?? false).Cast<UpnpAdvertisementMessage>())
                await ProcessServiceAsync(sMsg, token);
        }

        // 2. Process Search Responses
        List<UpnpDiscoveryResponse> responses = [.. messages
            .Where(m => !m.IsAdvertisement)
            .Select(m => m.Response)
            .Cast<UpnpDiscoveryResponse>()];

        if (responses.Count > 0)
        {
            // Deduplicate responses in this batch
            IEnumerable<UpnpDiscoveryResponse> uniqueResponses = responses.Distinct(UpnpUniqueServiceNameComparer.Instance);
            foreach (UpnpDiscoveryResponse? response in uniqueResponses)
            {
                await ProcessFoundDeviceAsync(
                    response.UniqueServiceName.DeviceUuid,
                    response.GetSafestLocation(),
                    response.CacheControlMaxAge,
                    response.BootId,
                    response,
                    token,
                    isUpdateOp: false
                );
                // Handle Search-Specific Service Logic
                if (response.SearchTarget.IsService)
                {
                    if (_deviceCache.TryGetValue(response.UniqueServiceName.DeviceUuid, out UpnpDevice? device) && device is not null)
                    {
                        UpnpService? service = device.FindService(response.SearchTarget);
                        if (service is not null)
                            SafeInvoke(ServiceFound, service);
                    }
                }
            }
        }
    }

    // --- 2. Core Processing Logic ---
    private async Task ProcessFoundDeviceAsync(
        UniqueDeviceName udn, Uri? location,
        TimeSpan? maxAge, int? bootId, UpnpDiscoveryMessage sourceMessage, CancellationToken token, bool isUpdateOp = false)
    {
        try
        {
            bool isKnownDevice = _deviceCache.TryGetValue(udn, out UpnpDevice? existingDevice);

            if (location is null)
            {
                if (isKnownDevice && existingDevice is not null)
                {
                    UpdateCache(udn, existingDevice, maxAge);
                }
                return;
            }

            // Optimization: Skip XML download if purely a refresh
            if (!sourceMessage.IsAdvertisement && isKnownDevice && existingDevice is not null)
            {
                UpdateCache(udn, existingDevice, maxAge);
                return;
            }

            // BootID check BEFORE the description cache: a rebooted device
            // (same location, new boot id) must not serve the old description.
            bool isRebooted = CheckIfRebooted(udn, bootId);
            if (isRebooted)
                _descriptionsCache.Remove(location);

            // FIX 2 Implementation: Throttle XML downloads
            UpnpDescription? description;
            await _httpDownloadSemaphore.WaitAsync(token);
            try
            {
                description = await _descriptionsCache.GetOrCreateAsync(
                    location,
                    CreateDescriptionCacheEntryAsync(sourceMessage, token));
            }
            finally
            {
                _ = _httpDownloadSemaphore.Release();
            }

            if (description is null) return;

            UpnpDevice? device = description.FindDevice(udn);
            if (device is null) return;

            UpdateCache(udn, device, maxAge);

            if (isUpdateOp || isKnownDevice)
            {
                SafeInvoke(DeviceUpdated, device);
            }
            else
            {
                // Logic adjustment: if rebooted, we treat it as "Found" again for UI reasons usually
                if (isRebooted || !isKnownDevice)
                    SafeInvoke(DeviceFound, device);
                else
                    SafeInvoke(DeviceUpdated, device);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            SafeInvoke(ExceptionOccurred, ex);
        }
    }

    private bool CheckIfRebooted(UniqueDeviceName udn, int? newBootId)
    {
        if (newBootId is null) return false;

        // Per-call result slot: each thread reads only the flag its own
        // AddOrUpdate factory wrote (factory runs under the dictionary lock).
        int[] rebooted = [0];

        _ = _bootIds.AddOrUpdate(udn,
            addValue: newBootId.Value,
            updateValueFactory: (key, oldBootId) =>
            {
                if (newBootId.Value != oldBootId)
                {
                    rebooted[0] = 1;
                    return newBootId.Value;
                }
                return oldBootId;
            });

        return rebooted[0] == 1;
    }

    private void ProcessByeBye(UniqueDeviceName udn)
    {
        if (_deviceCache.TryGetValue(udn, out UpnpDevice? item))
        {
            _deviceCache.Remove(udn);
            if (item is not null)
                SafeInvoke(DeviceByeBye, item);
        }
    }

    private async Task ProcessServiceAsync(UpnpAdvertisementMessage sMessage, CancellationToken token)
    {
        try
        {
            Uri? loc = sMessage.GetSafestLocation();
            if (loc is null) return;

            UpnpDescription? description = await _descriptionsCache.GetOrCreateAsync(
                loc,
                CreateDescriptionCacheEntryAsync(sMessage, token));

            if (description is null) return;

            UniqueDeviceName udn = sMessage.UniqueServiceName.DeviceUuid;

            if (_deviceCache.TryGetValue(udn, out UpnpDevice? device) && device is not null)
            {
                UpnpDevice? updatedDevice = description.FindDevice(udn);
                if (updatedDevice is not null)
                {
                    UpdateCache(udn, updatedDevice, sMessage.CacheControlMaxAge);
                    SafeInvoke(DeviceUpdated, updatedDevice);

                    if (sMessage.NotificationType.IsService)
                    {
                        UpnpService? service = updatedDevice.FindService(sMessage.NotificationType);
                        if (service is not null)
                            SafeInvoke(ServiceFound, service);
                    }
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            SafeInvoke(ExceptionOccurred, ex);
        }
    }

    // --- 3. Search & Multicast Listeners (The Producers) ---

    public async Task StartDiscoveryAsync(TimeSpan searchDuration = default, CancellationToken token = default)
    {
        // If searchDuration is provided, we create a token that cancels after that time.
        // Otherwise, we use the provided token (infinite listening).
        CancellationToken listeningToken = token;

        if (searchDuration != default)
        {
            CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(token);
            cts.CancelAfter(searchDuration);
            listeningToken = cts.Token;
        }

        await StartMulticastListeningAsync(listeningToken);
    }

    private async Task StartMulticastListeningAsync(CancellationToken token)
    {
        // Port 0 (OS-assigned): 1900 is the UPnP device port and is often
        // reserved/privileged; a control point only needs the multicast group.
        using UdpClient uClient = new();
        uClient.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        uClient.Client.Bind(new IPEndPoint(IPAddress.Any, 0));
        uClient.Ttl = 4;

        JoinMulticastGroups(uClient);

        while (!token.IsCancellationRequested)
        {
            try
            {
                UdpReceiveResult result = await uClient.ReceiveAsync(token);
                UpnpDiscoveryMessage? msg = Utils.ProcessUdpReceiveResult(result);

                if (msg is not null && msg.IsAdvertisement)
                {
                    // Fast hand-off to the processing channel
                    _ = _incomingChannel.Writer.TryWrite(msg);
                }
            }
            catch (OperationCanceledException) { break; }
            catch (SocketException) { /* Ignore typical UDP errors */ }
            catch (Exception ex)
            {
                SafeInvoke(ExceptionOccurred, ex);
            }
        }
    }

    public async Task<IReadOnlyCollection<UpnpDiscoveryResponse>> SendDiscoveryRequestAsync(
        string searchTarget = "ssdp:all", IPEndPoint? hostEP = null,
        TimeSpan maxDelay = default, CancellationToken token = default)
    {
        // Shared array pool to minimize GC pressure
        byte[] array = ArrayPool<byte>.Shared.Rent(1500); //MTU usual limit
        try
        {
            TimeSpan searchDuration = hostEP is null
                ? TimeSpan.FromSeconds(Math.Clamp(maxDelay.TotalSeconds, 1, 5))
                : TimeSpan.FromSeconds(1);

            if (!_mHelper.TryWriteDiscoveryRequest(array, hostEP, searchTarget, searchDuration, out int messageByteSize))
                throw new InvalidOperationException("Failed to write discovery request to buffer.");

            ReadOnlyMemory<byte> messagePacket = array.AsMemory(..messageByteSize);

            return hostEP is not null
                ? await SendUnicastSearchAsync(messagePacket, hostEP, searchTarget, searchDuration, token)
                : await SendMulticastSearchAsync(messagePacket, searchTarget, searchDuration, token);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(array);
        }
    }

    private async Task<IReadOnlyCollection<UpnpDiscoveryResponse>> SendMulticastSearchAsync(
        ReadOnlyMemory<byte> packet, string searchTarget, TimeSpan searchDuration, CancellationToken token)
    {
        List<IPAddress> interfaces =
        [
            .. NetworkInterface.GetAllNetworkInterfaces()
            .Where(ni => ni.OperationalStatus == OperationalStatus.Up &&
                         ni.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                         ni.SupportsMulticast)
            .SelectMany(ni => ni.GetIPProperties().UnicastAddresses)
            .Where(ua => ua.Address.AddressFamily == AddressFamily.InterNetwork)
            .Select(ua => ua.Address)
        ];

        if (interfaces.Count == 0)
            throw new InvalidOperationException("No valid IPv4 interfaces found for discovery.");

        // Listen for Duration + 500ms buffer
        using CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        cts.CancelAfter(searchDuration.Add(TimeSpan.FromMilliseconds(500)));

        List<Task<IEnumerable<UpnpDiscoveryResponse>>> searchTasks
            = [.. interfaces.Select(ip => SearchOnInterfaceAsync(ip, packet, Utils.MulticastEP, searchTarget, cts.Token))];

        IEnumerable<UpnpDiscoveryResponse>[] results = await Task.WhenAll(searchTasks);

        // Aggregate and Deduplicate results for the return value
        HashSet<UpnpDiscoveryResponse> uniqueResponses = new(UpnpUniqueServiceNameComparer.Instance);
        foreach (IEnumerable<UpnpDiscoveryResponse>? batch in results)
        {
            foreach (UpnpDiscoveryResponse? response in batch)
            {
                _ = uniqueResponses.Add(response);
            }
        }

        return uniqueResponses;
    }

    private async Task<IEnumerable<UpnpDiscoveryResponse>> SearchOnInterfaceAsync(
        IPAddress localIp, ReadOnlyMemory<byte> packet, IPEndPoint target, string searchTarget, CancellationToken token)
    {
        List<UpnpDiscoveryResponse> foundItems = [];
        try
        {
            using UdpClient uClient = new(new IPEndPoint(localIp, 0));
            uClient.Ttl = 4;

            _ = await uClient.SendAsync(packet, target, token);

            while (!token.IsCancellationRequested)
            {
                try
                {
                    UdpReceiveResult result = await uClient.ReceiveAsync(token);
                    UpnpDiscoveryMessage? msg = Utils.ProcessUdpReceiveResult(result);

                    if (msg is not null && !msg.IsAdvertisement && MatchesSearchTarget(msg.Response, searchTarget))
                    {
                        // 1. Add to return list
                        foundItems.Add(msg);
                        // 2. Feed internal processing IMMEDIATELY
                        _ = _incomingChannel.Writer.TryWrite(msg);
                    }
                }
                catch (OperationCanceledException) { break; }
                catch (SocketException) { }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Search failed on {localIp}: {ex.Message}");
            SafeInvoke(ExceptionOccurred, ex);
        }
        return foundItems;
    }

    private async Task<IReadOnlyCollection<UpnpDiscoveryResponse>> SendUnicastSearchAsync(
        ReadOnlyMemory<byte> packet, IPEndPoint target, string searchTarget, TimeSpan duration, CancellationToken token)
    {
        using UdpClient uClient = new(new IPEndPoint(IPAddress.Any, 0));
        _ = await uClient.SendAsync(packet, target, token);

        List<UpnpDiscoveryResponse> responses = [];
        using CancellationTokenSource timeoutCts = new(duration.Add(TimeSpan.FromMilliseconds(500)));
        using CancellationTokenSource linkedCts = CancellationTokenSource.CreateLinkedTokenSource(token, timeoutCts.Token);

        try
        {
            while (!linkedCts.IsCancellationRequested)
            {
                UdpReceiveResult res = await uClient.ReceiveAsync(linkedCts.Token);
                UpnpDiscoveryMessage? msg = Utils.ProcessUdpReceiveResult(res);

                if (msg is not null && !msg.IsAdvertisement && MatchesSearchTarget(msg.Response, searchTarget))
                {
                    responses.Add(msg);
                    _ = _incomingChannel.Writer.TryWrite(msg);
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            SafeInvoke(ExceptionOccurred, ex);
        }
        return responses;
    }

    // --- 4. Helpers & Infrastructure ---

    // "ssdp:all" matches every response; otherwise the ST must match.
    private static bool MatchesSearchTarget(UpnpDiscoveryResponse response, string searchTarget)
    {
        return searchTarget.Equals("ssdp:all", StringComparison.OrdinalIgnoreCase)
            || response.SearchTarget.ToString().Equals(searchTarget, StringComparison.OrdinalIgnoreCase);
    }

    private static void JoinMulticastGroups(UdpClient client)
    {
        foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up ||
                nic.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                !nic.SupportsMulticast)
            {
                continue;
            }

            IPInterfaceProperties ipProps = nic.GetIPProperties();
            IPAddress? ipv4 = ipProps.UnicastAddresses
                .FirstOrDefault(ua => ua.Address.AddressFamily == AddressFamily.InterNetwork)?.Address;

            if (ipv4 is not null)
            {
                try { client.JoinMulticastGroup(Utils.MulticastEP.Address, ipv4); }
                catch { /* Ignore */ }
            }
        }
    }

    private void SafeInvoke<T>(EventHandler<T>? handler, T args)
    {
        try
        {
            handler?.Invoke(this, args);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Event Handler Exception: {ex}");
        }
    }

    private static Func<ICacheEntry, Task<UpnpDescription>> CreateDescriptionCacheEntryAsync(UpnpDiscoveryMessage aMessage, CancellationToken token = default)
    {
        return entry =>
        {
            entry.SlidingExpiration = aMessage.CacheControlMaxAge;
            entry.Size = 1;
            return Utils.GetUpnpDescription(aMessage, token);
        };
    }

    private void UpdateCache(UniqueDeviceName udn, UpnpDevice device, TimeSpan? maxAge)
    {
        MemoryCacheEntryOptions meco = new()
        {
            Size = 1,
            SlidingExpiration = maxAge,
        };
        _ = meco.RegisterPostEvictionCallback(DeviceCacheEntryEvicted);
        _ = _deviceCache.Set(udn, device, meco);
    }

    private void DeviceCacheEntryEvicted(object key, object? value, EvictionReason reason, object? state)
    {
        if (value is not null && reason == EvictionReason.Expired)
            SafeInvoke(DeviceExpired, (UpnpDevice)value);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (!_isDisposed)
        {
            if (disposing)
            {
                _shutdownCts.Cancel();
                _incomingChannel.Writer.Complete();
                try { _processingLoopTask.Wait(TimeSpan.FromSeconds(2)); }
                catch (AggregateException) { /* loop already shut down */ }
                _httpDownloadSemaphore.Dispose(); // Dispose semaphore
                _deviceCache.Dispose();
                _descriptionsCache.Dispose();
                _shutdownCts.Dispose();
            }
            _isDisposed = true;
        }
    }

    public void Dispose()
    {
        Dispose(disposing: true);
        GC.SuppressFinalize(this);
    }

    public async ValueTask DisposeAsync()
    {
        if (!_isDisposed)
        {
            _shutdownCts.Cancel();
            _incomingChannel.Writer.Complete();
            try { await _processingLoopTask; }
            catch (OperationCanceledException) { }
            _isDisposed = true;
        }
        _httpDownloadSemaphore.Dispose();
        _deviceCache.Dispose();
        _descriptionsCache.Dispose();
        _shutdownCts.Dispose();
        GC.SuppressFinalize(this);
    }
}