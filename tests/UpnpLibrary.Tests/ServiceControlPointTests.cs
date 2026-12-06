using System.Net;
using System.Net.Mime;
using System.Xml.Linq;
using UpnpLibrary.ControlPoints;
using UpnpLibrary.Uda.Common;
using UpnpLibrary.Uda.Common.Control.Actions;
using UpnpLibrary.Uda.Common.Control.Responses;
using UdaAction = UpnpLibrary.Uda.Common.Control.Actions.UdaAction;
using UpnpLibrary.Uda.Common.Control.Responses.Contents;
using UpnpLibrary.Uda.Common.Error;
using UpnpLibrary.Uda.Common.SCP;
using Xunit;

namespace UpnpLibrary.Tests;

public class ServiceControlPointTests
{
    private const string ServiceType = "urn:upnp-org:service:Power:1";

    private sealed class StubHttpHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;
        public List<HttpRequestMessage> Requests { get; } = [];

        public StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) => _responder = responder;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(_responder(request));
        }
    }

    private static HttpResponseMessage XmlResponse(HttpStatusCode status, string body)
    {
        var response = new HttpResponseMessage(status)
        {
            Content = new StringContent(body, System.Text.Encoding.UTF8, MediaTypeNames.Text.Xml),
            Version = new Version(1, 1),
            RequestMessage = new HttpRequestMessage()
        };
        response.Headers.Date = DateTimeOffset.Now;
        _ = response.Headers.TryAddWithoutValidation("Server", "TestServer/1.0");
        return response;
    }

    private static (ServiceControlPoint1_0 Point, StubHttpHandler Handler) CreatePoint(
        Func<HttpRequestMessage, HttpResponseMessage> responder)
    {
        var handler = new StubHttpHandler(responder);
        var client = new HttpClient(handler, disposeHandler: true);

        UpnpService service = new(
            new UpnpType(ServiceType),
            "uuid:root-udn::urn:upnp-org:serviceId:Power",
            new Uri("http://192.168.0.10:80/power.xml"),
            new Uri("http://192.168.0.10:80/power"),
            new Uri("http://192.168.0.10:80/power"));

        ServiceControlPointDefinition definition = ServiceControlPointDefinition.Parse(XElement.Parse($$"""
            <scpd xmlns="urn:schemas-upnp-org:device-1-0">
              <specVersion><major>1</major><minor>0</minor></specVersion>
              <actionList>
                <action>
                  <name>SetTarget</name>
                  <argumentList>
                    <argument>
                      <name>newTargetValue</name>
                      <direction>in</direction>
                      <relatedStateVariable>Target</relatedStateVariable>
                    </argument>
                  </argumentList>
                </action>
              </actionList>
              <serverState>
                <stateVariable sendEvents="false">
                  <name>Target</name>
                  <dataType>UI4</dataType>
                  <defaultValue>0</defaultValue>
                </stateVariable>
              </serverState>
            </scpd>
            """));

        return (new ServiceControlPoint1_0(service, definition, client, "TestApp", "1.0", handleClient: true), handler);
    }

    [Fact]
    public async Task SetAction_SendsSoapRequestAndParsesResponse()
    {
        (ServiceControlPoint1_0 point, StubHttpHandler handler) = CreatePoint(_ =>
            XmlResponse(HttpStatusCode.OK, $$"""
                <s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/" s:encodingStyle="http://schemas.xmlsoap.org/soap/encoding/">
                  <s:Body>
                    <u:SetTargetResponse xmlns:u="{{ServiceType}}" />
                  </s:Body>
                </s:Envelope>
                """));

        UdaAction action = new(ServiceType, "SetTarget", new Dictionary<string, object> { { "newTargetValue", "1" } });
        ActionResponse response = await point.SendActionRequestAsync(action, TestContext.Current.CancellationToken);

        Assert.True(response.Content.IsSuccess);
        Assert.Equal("SetTarget", response.Content.ActionName);
        Assert.Equal(ServiceType, response.Content.ServiceUrn);

        HttpRequestMessage request = handler.Requests.Single();
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal(new Uri("http://192.168.0.10:80/power"), request.RequestUri);
        HttpContent? requestContent = request.Content;
        Assert.NotNull(requestContent);
        string body = await requestContent.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("SetTarget", body);
        Assert.Contains("newTargetValue", body);
        Assert.Contains("1", body);
    }

    [Fact]
    public async Task QueryAction_ParsesReturnValue()
    {
        (ServiceControlPoint1_0 point, _) = CreatePoint(_ =>
            XmlResponse(HttpStatusCode.OK, $"""
                <s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/" s:encodingStyle="http://schemas.xmlsoap.org/soap/encoding/">
                  <s:Body>
                    <u:QueryStateVariableResponse xmlns:u="urn:upnp-org:service:Power:1">
                      <StateVariable>Target</StateVariable>
                      <return>1</return>
                    </u:QueryStateVariableResponse>
                  </s:Body>
                </s:Envelope>
                """));

        ActionResponse response = await point.SendActionRequestAsync(new QueryAction(ServiceType, "Target"), TestContext.Current.CancellationToken);

        var content = Assert.IsType<QueryActionResponseContent>(response.Content);
        Assert.NotNull(content.OutArguments);
        Assert.Equal("1", content.OutArguments["Target"]);
    }

    [Fact]
    public async Task FaultResponse_PopulatesErrorContent()
    {
        (ServiceControlPoint1_0 point, _) = CreatePoint(_ =>
            XmlResponse(HttpStatusCode.InternalServerError, $"""
                <s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/" s:encodingStyle="http://schemas.xmlsoap.org/soap/encoding/">
                  <s:Body>
                    <s:Fault>
                      <faultcode>s:Client</faultcode>
                      <faultstring>UPnPError</faultstring>
                      <detail>
                        <UPnPError xmlns="urn:schemas-upnp-org:control-1-0">
                          <errorCode>402</errorCode>
                          <errorDescription>Invalid Args</errorDescription>
                        </UPnPError>
                      </detail>
                    </s:Fault>
                  </s:Body>
                </s:Envelope>
                """));

        ActionResponse response = await point.SendActionRequestAsync(new QueryAction(ServiceType, "Target"), TestContext.Current.CancellationToken);

        Assert.False(response.Content.IsSuccess);
        UpnpError? error = response.Content.Error;
        Assert.NotNull(error);
        Assert.Equal(402, error.ErrorCode);
        Assert.Equal("Invalid Args", error.ErrorDescription);
    }

    [Fact]
    public async Task NonClientFault_ThrowsInvalidData()
    {
        (ServiceControlPoint1_0 point, _) = CreatePoint(_ =>
            XmlResponse(HttpStatusCode.InternalServerError, $"""
                <s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/" s:encodingStyle="http://schemas.xmlsoap.org/soap/encoding/">
                  <s:Body>
                    <s:Fault>
                      <faultcode>s:Server</faultcode>
                      <faultstring>Internal error</faultstring>
                    </s:Fault>
                  </s:Body>
                </s:Envelope>
                """));

        await Assert.ThrowsAsync<InvalidDataException>(() =>
            point.SendActionRequestAsync(new QueryAction(ServiceType, "Target"), TestContext.Current.CancellationToken));
    }
}
