using System.Collections.Immutable;
using System.Xml.Linq;

namespace UpnpLibrary.Uda.Common.SCP;

public record ScpStateVariable(
    bool SendEvents,
    bool? Multicast,
    string Name,
    string DataType,
    string? DefaultValue,
    ImmutableArray<string>? AllowedValues,
    AllowedValueRange? AllowedValueRange)
{

    internal static ScpStateVariable Parse(XElement element)
    {
        XAttribute? sendAttr = element.Attribute("sendEvents");
        bool send = sendAttr is null || sendAttr.Value == "yes";
        XAttribute? multiAttr = element.Attribute("multicast");
        bool? multi = multiAttr is not null ? multiAttr.Value == "yes" : null;
        string name = (element.Element(element.GetDefaultNamespace() + "name")?.Value) ?? throw new InvalidDataException();
        string dataType = element.Element(element.GetDefaultNamespace() + "dataType")?.Value ?? throw new InvalidDataException();
        string? defaultValue = element.Element(element.GetDefaultNamespace() + "defaultValue")?.Value;
        ImmutableArray<string>? allowedValues = null;
        AllowedValueRange? allowedRange = null;
        if (element.Element(element.GetDefaultNamespace() + "allowedValueList") is XElement aVL)
        {
            allowedValues = aVL.Elements(element.GetDefaultNamespace() + "allowedValue").Select(aV => aV.Value).ToImmutableArray();
        }
        else if (element.Element(element.GetDefaultNamespace() + "allowedValueRange") is XElement aVR)
        {
            string minimum = aVR.Element(element.GetDefaultNamespace() + "minimum")?.Value ?? throw new InvalidDataException();
            string maximum = aVR.Element(element.GetDefaultNamespace() + "maximum")?.Value ?? throw new InvalidDataException();
            string? step = aVR.Element(element.GetDefaultNamespace() + "step")?.Value;
            allowedRange = new AllowedValueRange()
            {
                Maximum = long.Parse(maximum),
                Minimum = long.Parse(minimum),
                Step = step is not null ? long.Parse(step) : null,
            };
        }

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
