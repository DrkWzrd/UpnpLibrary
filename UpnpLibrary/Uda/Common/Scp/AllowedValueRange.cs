namespace UpnpLibrary.Uda.Common.Scp;

public readonly struct AllowedValueRange
{
    public int Minimum { get; init; }
    public int Maximum { get; init; }
    public int? Step { get; init; }
}
