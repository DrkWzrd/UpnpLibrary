using UpnpLibrary.Uda;

namespace UpnpLibrary;

public static class UpnpSearchService
{

    private static readonly Lazy<IUpnpSearchService> _lazyInstance = new(() => new UpnpSearchServiceImpl(UpnpDiscoveryMessages2_0.Instance));

    public static IUpnpSearchService Instance { get; } = _lazyInstance.Value;

}
