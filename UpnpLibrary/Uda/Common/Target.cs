using UpnpLibrary.Uda.Common;

namespace UpnpLibrary.Uda.Common;

public record Target
{
    private readonly string _st;
    private readonly bool _isDevice;

    public UniqueDeviceName? Uuid { get; }
    public bool IsUpnpRootDevice { get; }
    public bool IsDevice => IsUpnpRootDevice || _isDevice;
    public UpnpType? Type { get; }
    public bool IsService { get; }

    public Target(string st)
    {
        _st = st;
        if (st.Equals("upnp:rootdevice", StringComparison.OrdinalIgnoreCase))
        {
            IsUpnpRootDevice = true;
            _isDevice = true;
            return;
        }
        if (UniqueDeviceName.TryParse(st, out var udn))
        {
            Uuid = udn;
            _isDevice = true;
            return;
        }
        if (UpnpType.TryParse(st, out var uType))
        {
            Type = uType;
            _isDevice = uType.IsDevice;
            IsService = uType.IsService;
            return;
        }
        throw new InvalidDataException("The string is not a valid st.");
    }

    public override string ToString()
    {
        return _st;
    }

    public static implicit operator Target(string nt)
    {
        return new Target(nt);
    }

    bool IEquatable<Target>.Equals(Target? other)
    {
        return other is not null
            && _isDevice.Equals(other._isDevice)
            && _st.Equals(other._st, StringComparison.OrdinalIgnoreCase);
    }
}
