namespace UpnpLibrary.Uda.Common.SCP;

public readonly struct AllowedValueRange
{
    public int Minimum { get; init; }
    public int Maximum { get; init; }
    public int? Step { get; init; }
}
