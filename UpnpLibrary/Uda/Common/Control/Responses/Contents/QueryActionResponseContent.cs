namespace UpnpLibrary.Uda.Common.Control.Responses.Contents;

public record QueryActionResponseContent : ActionResponseContent
{

    public QueryActionResponseContent(string serviceUrn, string variableName, string value)
        : base("QueryStateVariable", serviceUrn, new Dictionary<string, string>() { { variableName, value } })
    {
    }
}

