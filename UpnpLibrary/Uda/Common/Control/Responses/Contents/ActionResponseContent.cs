using System.Diagnostics.CodeAnalysis;
using System.Text;
using UpnpLibrary.Uda.Common.Error;

namespace UpnpLibrary.Uda.Common.Control.Responses.Contents;

public record ActionResponseContent
{

    public UpnpError? Error { get; }
    public string? ActionName { get; }
    public string? ServiceUrn { get; }
    public IReadOnlyDictionary<string, string>? OutArguments { get; }

    [MemberNotNullWhen(false, nameof(Error))]
    [MemberNotNullWhen(true, nameof(ActionName), nameof(ServiceUrn))]
    public bool IsSuccess => Error is null;

    public ActionResponseContent(UpnpError error)
    {
        Error = error;
    }

    public ActionResponseContent(string actionName, string serviceUrn, IReadOnlyDictionary<string, string>? arguments)
    {
        ActionName = actionName;
        ServiceUrn = serviceUrn;
        OutArguments = arguments;
    }

    public override string ToString()
    {
        return IsSuccess
            ? GetString()
            : $"{ServiceUrn}#{ActionName} error: {Error.ErrorCode}, {Error.ErrorDescription}";
    }

    protected virtual string GetString()
    {
        StringBuilder sb = new(128);
        _ = sb.Append($"{ServiceUrn}#{ActionName} success");
        if (OutArguments is not null)
        {
            _ = sb.AppendLine(":");
            foreach (KeyValuePair<string, string> kvp in OutArguments)
                _ = sb.AppendLine($"{kvp.Key}: {kvp.Value}");
        }
        return sb.ToString(0, sb.Length - Environment.NewLine.Length);
    }
}

