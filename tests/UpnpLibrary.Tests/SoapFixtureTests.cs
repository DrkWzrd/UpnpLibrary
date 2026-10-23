using System.Xml.Linq;
using UpnpLibrary.Server;
using UpnpLibrary.Uda.Common.Error;

namespace UpnpLibrary.Tests;

/// <summary>
/// Checks the library's SOAP helpers against real-world envelopes (from async_upnp_client, MIT)
/// and verifies the generated envelopes match the format the fixtures use.
/// </summary>
public class SoapFixtureTests
{
    [Fact]
    public void ParseRequest_Real_World_Envelope()
    {
        (string action, IReadOnlyDictionary<string, string> arguments) =
            SoapXml.ParseRequest(FixtureHelper.Read("soap/action_request.xml"));

        Assert.Equal("SetValues", action);
        Assert.Equal("foo", arguments["In_Var1_str"]);
    }

    [Fact]
    public void ParseRequest_Rejects_Response_Envelope()
    {
        Assert.Throws<InvalidDataException>(
            () => SoapXml.ParseRequest(FixtureHelper.Read("soap/SetVolume_response.xml")));
    }

    [Fact]
    public void Real_World_Response_Envelope_Parses()
    {
        XElement root = XElement.Parse(FixtureHelper.Read("soap/action_response.xml"));

        Assert.Equal("Envelope", root.Name.LocalName);
        Assert.Equal("http://schemas.xmlsoap.org/soap/envelope/", root.Name.NamespaceName);

        XElement body = root.Elements().First(e => e.Name.LocalName == "Body");
        XElement response = body.Elements().First();
        Assert.Equal("SetValuesResponse", response.Name.LocalName);
        Assert.Equal("urn:schemas-upnp-org:service:TestServerService:1", response.Name.NamespaceName);
        Assert.Equal("foo", response.Elements().First(e => e.Name.LocalName == "TestVariable_str").Value);
        Assert.Equal("0", response.Elements().First(e => e.Name.LocalName == "EventableTextVariable_ui4").Value);
    }

    [Fact]
    public void WriteResponseEnvelope_Round_Trips()
    {
        string envelope = SoapXml.WriteResponseEnvelope(
            "urn:schemas-upnp-org:service:RenderingControl:1",
            "GetVolume",
            new Dictionary<string, string> { ["CurrentVolume"] = "3" });

        XElement root = XElement.Parse(envelope);
        XElement body = root.Elements().First(e => e.Name.LocalName == "Body");
        XElement response = body.Elements().First();
        Assert.Equal("GetVolumeResponse", response.Name.LocalName);
        Assert.Equal("urn:schemas-upnp-org:service:RenderingControl:1", response.Name.NamespaceName);
        Assert.Equal("3", response.Elements().First(e => e.Name.LocalName == "CurrentVolume").Value);
    }

    [Fact]
    public void WriteFaultEnvelope_Matches_Real_World_Error_Format()
    {
        string envelope = SoapXml.WriteFaultEnvelope(new UpnpError(402, "Invalid Args"));

        XElement root = XElement.Parse(envelope);
        XElement fault = root.Elements().First(e => e.Name.LocalName == "Body").Elements().First(e => e.Name.LocalName == "Fault");
        Assert.Equal("s:Client", fault.Elements().First(e => e.Name.LocalName == "faultcode").Value);
        Assert.Equal("UPnPError", fault.Elements().First(e => e.Name.LocalName == "faultstring").Value);

        XElement upnpError = fault.Elements().First(e => e.Name.LocalName == "detail").Elements().First();
        Assert.Equal("UPnPError", upnpError.Name.LocalName);
        Assert.Equal("urn:schemas-upnp-org:control-1-0", upnpError.Name.NamespaceName);
        Assert.Equal("402", upnpError.Elements().First(e => e.Name.LocalName == "errorCode").Value);
        Assert.Equal("Invalid Args", upnpError.Elements().First(e => e.Name.LocalName == "errorDescription").Value);
    }

    [Fact]
    public void Real_World_Error_Envelope_Parses()
    {
        XElement root = XElement.Parse(FixtureHelper.Read("soap/GetVolume_error.xml"));

        XElement fault = root.Elements().First(e => e.Name.LocalName == "Body").Elements().First(e => e.Name.LocalName == "Fault");
        Assert.Equal("s:Client", fault.Elements().First(e => e.Name.LocalName == "faultcode").Value);
        XElement upnpError = fault.Elements().First(e => e.Name.LocalName == "detail").Elements().First();
        Assert.Equal("402", upnpError.Elements().First(e => e.Name.LocalName == "errorCode").Value);
        Assert.Equal("Invalid Args", upnpError.Elements().First(e => e.Name.LocalName == "errorDescription").Value);
    }
}
