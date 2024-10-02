using System.Diagnostics.CodeAnalysis;

namespace UpnpLibrary.Uda.Common;

public record UniqueDeviceName
{

    private readonly string _udn;

    public string Uuid { get; }

    public UniqueDeviceName(string udn)
    {
        _udn = udn;
        var split = udn.Split(':');
        if (split.Length < 2 || !split[0].Equals("uuid", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The string is not a valid uuid.");
        Uuid = split[1];
    }

    public override string ToString()
    {
        return _udn;
    }

    public static bool TryParse(string str, [NotNullWhen(true)] out UniqueDeviceName? udn)
    {
        try
        {
            udn = new UniqueDeviceName(str);
            return true;
        }
        catch
        {
            udn = null;
            return false;
        }
    }

    public static implicit operator UniqueDeviceName(string udn)
    {
        return new UniqueDeviceName(udn);
    }

    bool IEquatable<UniqueDeviceName>.Equals(UniqueDeviceName? other)
    {
        return other is not null
            && _udn.Equals(other._udn, StringComparison.OrdinalIgnoreCase);
    }
}
