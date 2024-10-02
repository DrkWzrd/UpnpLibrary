using UpnpLibrary.Uda.Common;

namespace UpnpLibrary.Uda.Common;

public record UniqueServiceName
{
    private readonly string _usn;

    public UniqueDeviceName DeviceUuid { get; }

    public Target Target { get; }

    public bool IsRootDevice => Target.IsUpnpRootDevice;

    public UniqueServiceName(string usn)
    {
        _usn = usn;
        var split = usn.Split("::");
        DeviceUuid = split[0];
        Target = split.Length > 1 ? split[1] : split[0];
    }

    public override string ToString()
    {
        return _usn;
    }

    public static implicit operator UniqueServiceName(string usn)
    {
        return new UniqueServiceName(usn);
    }

    bool IEquatable<UniqueServiceName>.Equals(UniqueServiceName? other)
    {
        return other is not null
            && _usn.Equals(other._usn, StringComparison.OrdinalIgnoreCase);
    }
}
