using System.Collections.Immutable;
using System.Xml.Linq;

namespace UpnpLibrary.Uda.Common.Scp;

public record ScpStateVariable(
    bool SendEvents,
    bool? Multicast,
    string Name,
    string DataType,
    string? DefaultValue,
    IReadOnlyCollection<string>? AllowedValues,
    AllowedValueRange? AllowedValueRange)
{

    internal static ScpStateVariable Parse(XElement element)
    {
        XNamespace ns = element.GetDefaultNamespace();

        string GetRequiredElementValue(XElement parent, string name) =>
            parent.Element(ns + name)?.Value ?? throw new InvalidDataException($"Missing {name}");

        var send = element.Attribute("sendEvents")?.Value == "yes";
        bool? multi = element.Attribute("multicast")?.Value == "yes" ? true : null;
        var name = GetRequiredElementValue(element, "name");
        var dataType = GetRequiredElementValue(element, "dataType");
        var defaultValue = element.Element(ns + "defaultValue")?.Value;

        var allowedValues = element.Element(ns + "allowedValueList")?
            .Elements(ns + "allowedValue")
            .Select(e => e.Value)
            .ToImmutableList();

        var allowedRangeElement = element.Element(ns + "allowedValueRange");
        AllowedValueRange? allowedRange = allowedRangeElement is not null
            ? new AllowedValueRange
            {
                Minimum = int.Parse(GetRequiredElementValue(element, "minimum")),
                Maximum = int.Parse(GetRequiredElementValue(element, "maximum")),
                Step = allowedRangeElement.Element(ns + "step")?.Value is string step ? int.Parse(step) : (int?)null
            }
            : null;

        return new ScpStateVariable(send, multi, name, dataType, defaultValue, allowedValues, allowedRange);
    }

    internal static Type GetDataType(string dataType)
    {
        return dataType switch
        {
            "ui1" => typeof(byte),
            "ui2" => typeof(ushort),
            "ui4" => typeof(uint),
            "i1" => typeof(sbyte),
            "i2" => typeof(short),
            "i4" => typeof(int),
            "int" => typeof(int),
            "r4" => typeof(float),
            "r8" => typeof(double),
            "number" => typeof(double),
            "fixed.14.4" => typeof(double),
            "char" => typeof(char),
            "string" => typeof(string),
            "date" => typeof(DateOnly),
            "dateTime" => typeof(DateTime),
            "dateTime.tz" => typeof(DateTimeOffset),
            "time" => typeof(TimeOnly),
            "time.tz" => typeof(DateTimeOffset),
            "boolean" => typeof(bool),
            "bin.base64" => typeof(byte[]),
            "bin.hex" => typeof(byte[]),
            "uri" => typeof(Uri),
            "uuid" => typeof(Guid),
            _ => typeof(object)
        };
    }

}
