using System.Diagnostics.CodeAnalysis;

namespace UpnpLibrary.Uda.Common.Discovery;

public class UpnpUniqueServiceNameComparer : IEqualityComparer<UpnpAdvertisementMessage>, IEqualityComparer<UpnpDiscoveryResponse>
{
    public static UpnpUniqueServiceNameComparer Instance => field ??= new UpnpUniqueServiceNameComparer();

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
        return obj.UniqueServiceName.GetHashCode();
    }

    public int GetHashCode([DisallowNull] UpnpDiscoveryResponse obj)
    {
        return obj.UniqueServiceName.GetHashCode();
    }
}
