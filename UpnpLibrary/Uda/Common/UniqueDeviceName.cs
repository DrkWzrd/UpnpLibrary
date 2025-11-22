using System.Diagnostics.CodeAnalysis;

namespace UpnpLibrary.Uda.Common;

public record UniqueDeviceName
{

    private readonly string _udn;

    public string Uuid { get; }

    public UniqueDeviceName(string udn)
    {
        _udn = udn;
        string[] split = udn.Split(':');
        if (split.Length < 2 || !split[0].Equals("uuid", StringComparison.InvariantCultureIgnoreCase))
            throw new InvalidDataException();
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
}
