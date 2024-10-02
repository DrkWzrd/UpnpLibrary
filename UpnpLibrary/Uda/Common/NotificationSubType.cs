namespace UpnpLibrary.Uda.Common;

public record NotificationSubType
{

    public static readonly NotificationSubType Alive = new("ssdp:alive");
    public static readonly NotificationSubType Update = new("ssdp:update");
    public static readonly NotificationSubType ByeBye = new("ssdp:byebye");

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
        if (nts.Contains("alive"))
            return Alive;
        else if (nts.Contains("byebye"))
            return ByeBye;
        else if (nts.Contains("update"))
            return Update;
        throw new InvalidCastException("The string is not a valid notification subtype.");
    }

    bool IEquatable<NotificationSubType>.Equals(NotificationSubType? other)
    {
        return other is not null
            && _subType.Equals(other._subType, StringComparison.OrdinalIgnoreCase);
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
