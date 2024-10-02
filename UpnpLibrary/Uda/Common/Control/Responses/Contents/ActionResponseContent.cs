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
        if (IsSuccess)
        {
            var sb = new StringBuilder(128);
            sb.Append($"{ServiceUrn}#{ActionName} success");
            if (OutArguments is not null)
            {
                sb.AppendLine(":");
                foreach (var kvp in OutArguments)
                    sb.AppendLine($"{kvp.Key}: {kvp.Value}");
            }
            return sb.ToString();
        }

        return $"{ServiceUrn}#{ActionName} error: {Error.ErrorCode}, {Error.ErrorDescription}";
    }
}

