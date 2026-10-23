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
        string[] split = serviceType.Split(':');
        if (split.Length == 5 && split[0].Equals("urn", StringComparison.InvariantCultureIgnoreCase))
        {
            bool isService = split[2].Equals("service", StringComparison.InvariantCultureIgnoreCase);
            bool isDevice = split[2].Equals("device", StringComparison.InvariantCultureIgnoreCase);
            if (!isService && !isDevice)
                throw new InvalidDataException();
            Domain = split[1];
            IsService = isService;
            Type = split[3];
            Version = int.TryParse(split[4], out int v) ? v : 1;
            return;
        }

        // Legacy two-part device types (e.g. "RootDevice:1") are common in the wild.
        if (split.Length == 2)
        {
            Domain = string.Empty;
            IsService = false;
            Type = split[0];
            Version = int.TryParse(split[1], out int legacy) ? legacy : 1;
            return;
        }

        throw new InvalidDataException();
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
}
