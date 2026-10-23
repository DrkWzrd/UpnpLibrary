namespace UpnpLibrary.Uda.Common;

public record SpecVersion(int Major, int Minor)
{
    public static readonly SpecVersion Upnp10 = new(1, 0);
    public static readonly SpecVersion Upnp11 = new(1, 1);
    public static readonly SpecVersion Upnp20 = new(2, 0);
}
