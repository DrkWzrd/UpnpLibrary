using System.Diagnostics.CodeAnalysis;

namespace UpnpLibrary.Uda.Common;

public record UpnpType
{

    private readonly string _serviceType;

    public string Domain { get; }

    public bool IsService { get; }

    public bool IsDevice => !IsService;

    public string Type { get; }

    public int Version { get; }

    public UpnpType(string serviceType)
    {
        _serviceType = serviceType;
        var split = serviceType.Split(':');
        if (split.Length != 5
            || !split[0].Equals("urn", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException();
        var isService = split[2].Equals("service", StringComparison.OrdinalIgnoreCase);
        var isDevice = split[2].Equals("device", StringComparison.OrdinalIgnoreCase);
        if (!isService && !isDevice)
            throw new InvalidDataException("Invalid service type.");
        Domain = split[1];
        IsService = isService;
        Type = split[3];
        Version = int.TryParse(split[4], out var v) ? v : 1;
    }

    public override string ToString()
    {
        return _serviceType;
    }

    public static bool TryParse(string str, [NotNullWhen(true)] out UpnpType? uType)
    {
        try
        {
            uType = new UpnpType(str);
            return true;
        }
        catch
        {
            uType = null;
            return false;
        }
    }

    public static implicit operator UpnpType(string serviceType)
    {
        return new UpnpType(serviceType);
    }

    bool IEquatable<UpnpType>.Equals(UpnpType? other)
    {
        return other is not null
            && _serviceType.Equals(other._serviceType, StringComparison.OrdinalIgnoreCase);
    }
}
