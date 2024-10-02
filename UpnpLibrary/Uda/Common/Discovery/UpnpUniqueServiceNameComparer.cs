using System.Diagnostics.CodeAnalysis;

namespace UpnpLibrary.Uda.Common.Discovery;

public class UpnpUniqueServiceNameComparer : IEqualityComparer<UpnpAdvertisementMessage>, IEqualityComparer<UpnpDiscoveryResponse>
{
    private static UpnpUniqueServiceNameComparer? _instance;

    public static UpnpUniqueServiceNameComparer Instance => _instance ??= new UpnpUniqueServiceNameComparer();

    public bool Equals(UpnpAdvertisementMessage? x, UpnpAdvertisementMessage? y)
    {
        return x?.UniqueServiceName == y?.UniqueServiceName;
    }

    public bool Equals(UpnpDiscoveryResponse? x, UpnpDiscoveryResponse? y)
    {
        return x?.UniqueServiceName == y?.UniqueServiceName;
    }

    public int GetHashCode([DisallowNull] UpnpAdvertisementMessage obj)
    {
        return HashCode.Combine(obj.UniqueServiceName);
    }

    public int GetHashCode([DisallowNull] UpnpDiscoveryResponse obj)
    {
        return HashCode.Combine(obj.UniqueServiceName);
    }
}
