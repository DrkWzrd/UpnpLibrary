namespace UpnpLibrary.Uda.Common;

public record NotificationSubType
{

    public static readonly NotificationSubType Alive = new("ssdp:alive");
    public static readonly NotificationSubType Update = new("ssdp:update");
    public static readonly NotificationSubType ByeBye = new("ssdp:byebye");
    public static readonly NotificationSubType PropChange = new("upnp:propchange");

    private readonly string _subType;

    private NotificationSubType(string subType)
    {
        _subType = subType;
    }

    public override string ToString()
    {
        return _subType;
    }

    public static implicit operator NotificationSubType(string nts)
    {
        if (nts.Contains("alive")
            || nts.EndsWith(":notify", StringComparison.OrdinalIgnoreCase))
            return Alive;
        else if (nts.Contains("byebye"))
            return ByeBye;
        else if (nts.Contains("update"))
            return Update;
        throw new InvalidCastException();
    }

    public static IEnumerable<NotificationSubType> ValidNts(string upnpVersion)
    {
        return upnpVersion switch
        {
            "1.0" => ValidNts1_0(),
            "1.1" => ValidNts1_1(),
            "2.0" => ValidNts2_0(),
            _ => throw new NotSupportedException(),
        };
    }

    public static IEnumerable<NotificationSubType> ValidNts(int major, int minor)
    {
        return (major, minor) switch
        {
            (1, 0) => ValidNts1_0(),
            (1, 1) => ValidNts1_1(),
            (2, 0) => ValidNts2_0(),
            _ => throw new NotSupportedException(),
        };
    }

    private static IEnumerable<NotificationSubType> ValidNts1_0()
    {
        yield return Alive;
        yield return ByeBye;
    }

    private static IEnumerable<NotificationSubType> ValidNts1_1()
    {
        yield return Alive;
        yield return Update;
        yield return ByeBye;
    }

    private static IEnumerable<NotificationSubType> ValidNts2_0()
    {
        yield return Alive;
        yield return Update;
        yield return ByeBye;
    }
}
