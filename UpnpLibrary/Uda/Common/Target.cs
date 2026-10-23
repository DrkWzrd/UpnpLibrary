namespace UpnpLibrary.Uda.Common;

public record Target
{
    public static readonly Target All = new("ssdp:all");
    public static readonly Target UpnpRootDevice = new("upnp:rootdevice");
    public static readonly Target UpnpEvent = new("upnp:event");

    private readonly string _st;

    public UniqueDeviceName? Uuid { get; }
    public bool IsUpnpRootDevice { get; }
    public bool IsDevice => IsUpnpRootDevice || field;
    public UpnpType? Type { get; }
    public bool IsService { get; }

    public Target(string st)
    {
        _st = st;
        if (st.Equals("ssdp:all", StringComparison.InvariantCultureIgnoreCase)
            || st.Equals("upnp:event", StringComparison.InvariantCultureIgnoreCase))
            return;
        if (st.Equals("upnp:rootdevice", StringComparison.InvariantCultureIgnoreCase))
        {
            IsUpnpRootDevice = true;
            IsDevice = true;
            return;
        }
        if (UniqueDeviceName.TryParse(st, out UniqueDeviceName? udn))
        {
            Uuid = udn;
            IsDevice = true;
            return;
        }
        if (UpnpType.TryParse(st, out UpnpType? uType))
        {
            Type = uType;
            IsDevice = uType.IsDevice;
            IsService = uType.IsService;
            return;
        }
        throw new InvalidDataException();
    }

    public override string ToString()
    {
        return _st;
    }

    public static implicit operator Target(string nt)
    {
        return new Target(nt);
    }
}
