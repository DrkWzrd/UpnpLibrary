using UpnpLibrary.Uda.Common.Control.Responses.Contents;

namespace UpnpLibrary.Uda.Common.Control.Responses;

public record ActionResponse(DateTimeOffset DateTime, string Server, ActionResponseContent Content)
{
    public override string ToString()
    {
        return $"""
            Action response ({DateTime}, {Server})
            {Content}
            """;
    }
}