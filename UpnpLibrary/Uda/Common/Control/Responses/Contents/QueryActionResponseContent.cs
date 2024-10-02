using System.Text;

namespace UpnpLibrary.Uda.Common.Control.Responses.Contents;

public record QueryActionResponseContent : ActionResponseContent
{

    public QueryActionResponseContent(string serviceUrn, string variableName, string value)
        : base("QueryStateVariable", serviceUrn, new Dictionary<string, string>() { { variableName, value } })
    {
    }

    public override string ToString()
    {
        var sb = new StringBuilder(128);
        sb.Append($"{ServiceUrn}#{ActionName} success");
        if (OutArguments is not null)
        {
            sb.AppendLine(":");
            foreach (var kvp in OutArguments)
                sb.AppendLine($"{kvp.Key}: {kvp.Value}");
        }
        return sb.ToString(0, sb.Length-2);
    }
}

