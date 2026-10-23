namespace UpnpLibrary.Uda.Common.SCP;

public readonly struct AllowedValueRange
{
    public long Minimum { get; init; }
    public long Maximum { get; init; }
    public long? Step { get; init; }
}
