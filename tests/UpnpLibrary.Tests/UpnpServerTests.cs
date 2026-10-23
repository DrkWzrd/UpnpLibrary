using System.Collections.Immutable;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Xml.Linq;
using UpnpLibrary.Server;
using UpnpLibrary.Uda;
using UpnpLibrary.Uda.Common;
using UpnpLibrary.Uda.Common.Control.Actions;
using UpnpLibrary.Uda.Common.Control.Responses.Contents;
using UpnpLibrary.Uda.Common.Error;
using UpnpLibrary.Uda.Common.SCP;

namespace UpnpLibrary.Tests;

public class UpnpServerTests
{
    private const string Uuid = "11111111-2222-3333-4444-555555555555";
    private const string PowerUrn = "urn:upnp-org:service:power:1";

    private static UpnpDescription BuildDescription(Uri baseUri)
    {
        UpnpDevice device = new(
            "urn:upnp-org:device:root:1", "Test Device", "DrkWzrd", null, null, "TestModel", null, null, null,
            $"uuid:{Uuid}", null,
            null,
            [new UpnpService(PowerUrn, "urn:upnp-org:serviceId:power",
                new Uri(baseUri, "scpd/PowerSCPD.xml"),
                new Uri(baseUri, "control/power"),
                new Uri(baseUri, "eventing/power"))],
            null, null)
        {
            IsRootDevice = true
        };
        return new UpnpDescription(new SpecVersion(1, 0), baseUri, device);
    }

    private static Task<ActionResponseContent> ActionHandler(UpnpType service, UdaAction action)
    {
        ActionResponseContent content = action.ActionName switch
        {
            "SetTarget" => new ActionResponseContent("SetTarget", service.ToString(),
                new Dictionary<string, string> { { "CurrentTarget", action.InArguments?["NewTargetValue"]?.ToString() ?? "" } }),
            "Fail" => new ActionResponseContent(new UpnpError(402, "Forbidden")),
            _ => new ActionResponseContent(action.ActionName, service.ToString(), null)
        };
        return Task.FromResult(content);
    }

    private static int GetFreePort()
    {
        TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    [Fact]
    public void DescriptionXml_RoundTrips()
    {
        Uri baseUri = new("http://localhost:18080/");
        string xml = UpnpDescriptionXmlWriter.WriteDescription(BuildDescription(baseUri));
        XDocument doc = XDocument.Parse(xml);
        XElement root = doc.Root ?? throw new InvalidDataException();
        UpnpDescription parsed = UpnpDescription.Parse(root, baseUri.ToString());

        Assert.Equal("Test Device", parsed.RootDevice.FriendlyName);
        Assert.Equal($"uuid:{Uuid}", parsed.RootDevice.UniqueDeviceName.ToString());
        UpnpService? service = parsed.FindService((Target)PowerUrn);
        Assert.NotNull(service);
        Assert.Equal("urn:upnp-org:serviceId:power", service!.ServiceId);
        Assert.Equal("/control/power", service.ControlUrl.AbsolutePath);
    }

    [Fact]
    public void ScpXml_RoundTrips()
    {
        ServiceControlPointDefinition scp = new(
            new SpecVersion(1, 0),
            [new ScpAction("SetTarget", [new ScpActionArgument("NewTargetValue", ScpActionArgumentDirection.In, false, "Target")])],
            [new ScpStateVariable(true, null, "Target", "boolean", "0", null, null)]);
        string xml = UpnpDescriptionXmlWriter.WriteScp(scp);
        XDocument doc = XDocument.Parse(xml);
        XElement root = doc.Root ?? throw new InvalidDataException();
        ServiceControlPointDefinition parsed = ServiceControlPointDefinition.Parse(root);

        ImmutableArray<ScpAction> actions = parsed.ActionList ?? [];
        var item = Assert.Single(actions);
        Assert.Equal("SetTarget", item.Name);
        ImmutableArray<ScpActionArgument> arguments = actions[0].ArgumentList ?? [];
        ScpActionArgument arg = arguments[0];
        Assert.Equal("NewTargetValue", arg.Name);
        Assert.Equal(ScpActionArgumentDirection.In, arg.Direction);
        Assert.Equal("Target", arg.RelatedStateVariable);
        var item_2 = Assert.Single(parsed.ServiceStateTable);
        Assert.Equal("boolean", item_2.DataType);
        Assert.Equal("0", parsed.ServiceStateTable[0].DefaultValue);
    }

    [Fact]
    public void SoapXml_ParseRequest_AndWriteResponse()
    {
        string request =
            """
            <s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/"><s:Body>
            <u:SetTargetRequest xmlns:u="urn:upnp-org:service:power:1"><u:NewTargetValue>1</u:NewTargetValue></u:SetTargetRequest>
            </s:Body></s:Envelope>
            """;
        (string actionName, IReadOnlyDictionary<string, string> arguments) = SoapXml.ParseRequest(request);
        Assert.Equal("SetTarget", actionName);
        Assert.Equal("1", arguments["NewTargetValue"]);

        string envelope = SoapXml.WriteResponseEnvelope(PowerUrn, "SetTarget",
            new Dictionary<string, string> { { "CurrentTarget", "1" } });
        XDocument doc = XDocument.Parse(envelope);
        XElement root = doc.Root ?? throw new InvalidDataException();
        XElement body = root.Element(Utils.SoapEnvelopeNs + "Body") ?? throw new InvalidDataException();
        XElement responseElement = body.Elements().First();
        Assert.Equal("SetTargetResponse", responseElement.Name.LocalName);
        Assert.Equal("1", responseElement.Elements().First(e => e.Name.LocalName == "CurrentTarget").Value);
    }

    [Fact]
    public void SoapXml_FaultEnvelope()
    {
        string fault = SoapXml.WriteFaultEnvelope(new UpnpError(402, "Forbidden"));
        XDocument doc = XDocument.Parse(fault);
        XElement? upnpError = doc.Descendants().FirstOrDefault(e => e.Name.LocalName == "UPnPError");
        Assert.NotNull(upnpError);
        Assert.Equal("402", upnpError!.Elements().First(e => e.Name.LocalName == "errorCode").Value);
        Assert.Equal("Forbidden", upnpError.Elements().First(e => e.Name.LocalName == "errorDescription").Value);
    }

    [Fact]
    public void Ssdp_Messages()
    {
        Uri baseUri = new("http://localhost:18080/");
        string notify = SsdpServer.BuildNotify($"uuid:{Uuid}::upnp:rootdevice", "upnp:rootdevice", $"uuid:{Uuid}:notify", baseUri, "TestServer/1.0", 7, 1800);
        Assert.Contains("NOTIFY * HTTP/1.1", notify);
        Assert.Contains($"USN: uuid:{Uuid}::upnp:rootdevice", notify);
        Assert.Contains($"NTS: uuid:{Uuid}:notify", notify);
        Assert.Contains("BOOTID.UPNP.ORG: 7", notify);
        Assert.Contains("CACHE-CONTROL: max-age=1800", notify);
        Assert.Contains($"LOCATION: {baseUri}", notify);

        string response = SsdpServer.BuildSearchResponse("upnp:rootdevice", $"uuid:{Uuid}::upnp:rootdevice", baseUri, "TestServer/1.0", 1800);
        Assert.Contains("HTTP/1.1 200 OK", response);
        Assert.Contains($"LOCATION: {baseUri}", response);
        Assert.Contains($"ST: upnp:rootdevice", response);
    }

    [Fact]
    public void Ssdp_FindMatchingSearchMessage()
    {
        Uri baseUri = new("http://localhost:18080/");
        SsdpServer server = new(baseUri, $"uuid:{Uuid}", [PowerUrn]);

        string match =
            """
            M-SEARCH * HTTP/1.1
            HOST: 239.255.255.250:1900
            ST: upnp:rootdevice
            MAN: "ssdp:discover"
            MX: 3
            """;
        string? response = server.FindMatchingSearchMessage(match);
        Assert.NotNull(response);
        Assert.Contains("HTTP/1.1 200 OK", response!);
        Assert.Contains($"USN: uuid:{Uuid}::upnp:rootdevice", response!);

        string serviceSearch =
            """
            M-SEARCH * HTTP/1.1
            HOST: 239.255.255.250:1900
            ST: urn:upnp-org:service:power:1
            MAN: "ssdp:discover"
            MX: 3
            """;
        response = server.FindMatchingSearchMessage(serviceSearch);
        Assert.NotNull(response);
        Assert.Contains($"{Uuid}::{PowerUrn}", response!);

        Assert.Null(server.FindMatchingSearchMessage(
            """
            M-SEARCH * HTTP/1.1
            HOST: 239.255.255.250:1900
            ST: urn:upnp-org:service:renderingControl:1
            MAN: "ssdp:discover"
            MX: 3
            """));
        Assert.Null(server.FindMatchingSearchMessage("GET / HTTP/1.1\r\n\r\n"));
    }

    [Fact]
    public async Task Server_ServesDescriptionAndScp()
    {
        int port = GetFreePort();
        Uri baseUri = new($"http://localhost:{port}/");
        ServiceControlPointDefinition scp = new(
            new SpecVersion(1, 0), null,
            [new ScpStateVariable(true, null, "Target", "boolean", null, null, null)]);
        UpnpDescription description = BuildDescription(baseUri);
        UpnpDeviceServer server = new(port, "localhost", description, ActionHandler,
            new Dictionary<UpnpType, ServiceControlPointDefinition> { { PowerUrn, scp } });
        await server.StartAsync(TestContext.Current.CancellationToken);
        try
        {
            using HttpClient client = new();
            string descXml = await client.GetStringAsync(baseUri.ToString(), TestContext.Current.CancellationToken);
            XDocument doc = XDocument.Parse(descXml);
            XElement root = doc.Root ?? throw new InvalidDataException();
            UpnpDescription parsed = UpnpDescription.Parse(root, baseUri.ToString());
            Assert.Equal("Test Device", parsed.RootDevice.FriendlyName);

            string scpXml = await client.GetStringAsync(new Uri(baseUri, "scpd/PowerSCPD.xml"), TestContext.Current.CancellationToken);
            XDocument scpDoc = XDocument.Parse(scpXml);
            ServiceControlPointDefinition parsedScp = ServiceControlPointDefinition.Parse(scpDoc.Root ?? throw new InvalidDataException());
            Assert.Single(parsedScp.ServiceStateTable);

            HttpResponseMessage missing = await client.GetAsync(new Uri(baseUri, "nope"), TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        }
        finally
        {
            await server.DisposeAsync();
        }
    }

    [Fact]
    public async Task Server_HandlesActionAndFault()
    {
        int port = GetFreePort();
        Uri baseUri = new($"http://localhost:{port}/");
        UpnpDescription description = BuildDescription(baseUri);
        UpnpDeviceServer server = new(port, "localhost", description, ActionHandler);
        await server.StartAsync(TestContext.Current.CancellationToken);
        try
        {
            using HttpClient client = new();
            string request =
                """
                <s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/"><s:Body>
                <u:SetTargetRequest xmlns:u="urn:upnp-org:service:power:1"><u:NewTargetValue>1</u:NewTargetValue></u:SetTargetRequest>
                </s:Body></s:Envelope>
                """;
            HttpResponseMessage response = await client.PostAsync(new Uri(baseUri, "control/power"), new StringContent(request, Encoding.UTF8, "text/xml"), TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.Contains("SetTargetResponse", body);
            Assert.Contains("CurrentTarget", body);

            string faultRequest =
                """
                <s:Envelope xmlns:s="http://schemas.xmlsoap.org/soap/envelope/"><s:Body>
                <u:FailRequest xmlns:u="urn:upnp-org:service:power:1"/>
                </s:Body></s:Envelope>
                """;
            HttpResponseMessage faultResponse = await client.PostAsync(new Uri(baseUri, "control/power"), new StringContent(faultRequest, Encoding.UTF8, "text/xml"), TestContext.Current.CancellationToken);
            string faultBody = await faultResponse.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
            Assert.Contains("<s:Fault>", faultBody);
            Assert.Contains("<errorCode>402</errorCode>", faultBody);
        }
        finally
        {
            await server.DisposeAsync();
        }
    }

    [Fact]
    public async Task Server_Eventing_SubscribeAndNotify()
    {
        int port = GetFreePort();
        int callbackPort = GetFreePort();
        Uri baseUri = new($"http://localhost:{port}/");
        UpnpDescription description = BuildDescription(baseUri);
        UpnpDeviceServer server = new(port, "localhost", description, ActionHandler);
        await server.StartAsync(TestContext.Current.CancellationToken);

        HttpListener callbackListener = new();
        callbackListener.Prefixes.Add($"http://localhost:{callbackPort}/");
        callbackListener.Start();

        try
        {
            using HttpClient client = new();

            Task<HttpListenerContext> eventTask = callbackListener.GetContextAsync();
            HttpRequestMessage subscribe = new(new HttpMethod("SUBSCRIBE"), new Uri(baseUri, "eventing/power"));
            subscribe.Headers.Add("NT", "upnp:event");
            subscribe.Headers.Add("CALLBACK", $"<http://localhost:{callbackPort}/callback>");
            subscribe.Headers.Add("TIMEOUT", "second-3600");
            HttpResponseMessage subResponse = await client.SendAsync(subscribe, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.OK, subResponse.StatusCode);
            string sid = subResponse.Headers.GetValues("SID").Single();

            Task<int> sentTask = server.Events.SendEventAsync(PowerUrn, new Dictionary<string, string> { { "Target", "1" } }, TestContext.Current.CancellationToken);

            HttpListenerContext eventContext = await eventTask;
            string eventBody;
            using (StreamReader reader = new(eventContext.Request.InputStream, Encoding.UTF8))
                eventBody = await reader.ReadToEndAsync(TestContext.Current.CancellationToken);
            Assert.Contains("propertyset", eventBody);
            Assert.Contains("Target", eventBody);
            Assert.Equal("1", eventContext.Request.Headers["SEQ"]);
            Assert.Equal(sid, eventContext.Request.Headers["SID"]);
            eventContext.Response.StatusCode = 200;
            eventContext.Response.Close();

            int sent = await sentTask;
            Assert.Equal(1, sent);

            HttpRequestMessage unsubscribe = new(new HttpMethod("UNSUBSCRIBE"), new Uri(baseUri, "eventing/power"));
            unsubscribe.Headers.Add("SID", sid);
            HttpResponseMessage unResponse = await client.SendAsync(unsubscribe, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.OK, unResponse.StatusCode);
            Assert.Equal(0, server.Events.SubscriberCount(PowerUrn));
        }
        finally
        {
            callbackListener.Stop();
            callbackListener.Close();
            await server.DisposeAsync();
        }
    }

    [Fact]
    public void Ssdp_BuildNotify_Ipv6Host()
    {
        string notify = SsdpServer.BuildNotify($"uuid:{Uuid}::upnp:rootdevice", "upnp:rootdevice", $"uuid:{Uuid}:notify",
            new Uri("http://localhost:18080/"), "TestServer/1.0", 7, 1800, Utils.MulticastEPv6);
        Assert.Contains("HOST: [ff02::fd]:1900", notify);
    }

    [Fact]
    public async Task Eventing_EventIncludesTimeoutHeader()
    {
        int callbackPort = GetFreePort();
        HttpListener callbackListener = new();
        callbackListener.Prefixes.Add($"http://localhost:{callbackPort}/");
        callbackListener.Start();

        using UpnpEventServer events = new($"uuid:{Uuid}");
        try
        {
            Task<HttpListenerContext> eventTask = callbackListener.GetContextAsync();
            (string sid, _) = events.Subscribe((UpnpType)PowerUrn, new Uri($"http://localhost:{callbackPort}/cb"), TimeSpan.FromSeconds(3600));

            Task<int> sentTask = events.SendEventAsync((UpnpType)PowerUrn, new Dictionary<string, string> { { "Target", "1" } }, TestContext.Current.CancellationToken);

            HttpListenerContext eventContext = await eventTask;
            Assert.Equal("second-3600", eventContext.Request.Headers["TIMEOUT"]);
            eventContext.Response.StatusCode = 200;
            eventContext.Response.Close();

            Assert.Equal(1, await sentTask);
        }
        finally
        {
            callbackListener.Stop();
            callbackListener.Close();
        }
    }

    [Fact]
    public async Task Eventing_PrunesSubscriberAfterRepeatedFailures()
    {
        // A closed port: every delivery fails.
        int deadPort = GetFreePort();
        using UpnpEventServer events = new($"uuid:{Uuid}");

        events.Subscribe((UpnpType)PowerUrn, new Uri($"http://localhost:{deadPort}/cb"), TimeSpan.FromHours(1));
        Assert.Equal(1, events.SubscriberCount((UpnpType)PowerUrn));

        for (int i = 0; i < UpnpEventServer.DefaultMaxConsecutiveFailures - 1; i++)
        {
            await events.SendEventAsync((UpnpType)PowerUrn, new Dictionary<string, string> { { "Target", "1" } }, TestContext.Current.CancellationToken);
        }
        Assert.Equal(1, events.SubscriberCount((UpnpType)PowerUrn));

        await events.SendEventAsync((UpnpType)PowerUrn, new Dictionary<string, string> { { "Target", "1" } }, TestContext.Current.CancellationToken);
        Assert.Equal(0, events.SubscriberCount((UpnpType)PowerUrn));
    }

    [Fact]
    public async Task Eventing_CustomPruningThreshold()
    {
        int deadPort = GetFreePort();
        using UpnpEventServer events = new($"uuid:{Uuid}", maxConsecutiveFailures: 2);
        Assert.Equal(2, events.MaxConsecutiveFailures);

        events.Subscribe((UpnpType)PowerUrn, new Uri($"http://localhost:{deadPort}/cb"), TimeSpan.FromHours(1));
        await events.SendEventAsync((UpnpType)PowerUrn, new Dictionary<string, string> { { "Target", "1" } }, TestContext.Current.CancellationToken);
        Assert.Equal(1, events.SubscriberCount((UpnpType)PowerUrn));
        await events.SendEventAsync((UpnpType)PowerUrn, new Dictionary<string, string> { { "Target", "1" } }, TestContext.Current.CancellationToken);
        Assert.Equal(0, events.SubscriberCount((UpnpType)PowerUrn));
    }

    [Fact]
    public void Eventing_RejectsInvalidPruningThreshold()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new UpnpEventServer($"uuid:{Uuid}", maxConsecutiveFailures: 0));
    }

    [Fact]
    public void Eventing_RenewalExtendsSubscription()
    {
        using UpnpEventServer events = new($"uuid:{Uuid}");
        (string sid, _) = events.Subscribe((UpnpType)PowerUrn, new Uri("http://localhost:18080/cb"), TimeSpan.FromSeconds(10));
        DateTimeOffset firstExpiry = events.TryGetSubscription(sid, out UpnpEventServer.Subscription? sub) ? sub!.Expires : DateTimeOffset.MinValue;

        // Renewal with the same SID keeps the SID and pushes the expiry further out.
        (string renewedSid, TimeSpan timeout) = events.Subscribe((UpnpType)PowerUrn, new Uri("http://localhost:18080/cb"), TimeSpan.FromHours(1), sid);
        Assert.Equal(sid, renewedSid);
        Assert.Equal(TimeSpan.FromHours(1), timeout);
        Assert.True(events.TryGetSubscription(sid, out sub));
        Assert.True(sub!.Expires > firstExpiry);

        // A renewal against a different service is rejected and creates a new SID.
        (string otherSid, _) = events.Subscribe((UpnpType)"urn:upnp-org:service:rendering:1", new Uri("http://localhost:18080/cb"), TimeSpan.FromHours(1), sid);
        Assert.NotEqual(sid, otherSid);
    }

    [Fact]
    public async Task Server_SupportsKeepAliveAndHead()
    {
        int port = GetFreePort();
        Uri baseUri = new($"http://localhost:{port}/");
        UpnpDeviceServer server = new(port, "localhost", BuildDescription(baseUri), ActionHandler);
        await server.StartAsync(TestContext.Current.CancellationToken);
        try
        {
            using HttpClient client = new();
            HttpResponseMessage getResponse = await client.GetAsync(baseUri, TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.OK, getResponse.StatusCode);
            string[] connection = getResponse.Headers.TryGetValues("Connection", out IEnumerable<string>? conn) ? [.. conn] : [];
            Assert.DoesNotContain("close", connection, StringComparer.OrdinalIgnoreCase);

            HttpResponseMessage headResponse = await client.SendAsync(new HttpRequestMessage(HttpMethod.Head, baseUri), TestContext.Current.CancellationToken);
            Assert.Equal(HttpStatusCode.OK, headResponse.StatusCode);
            Assert.Equal(getResponse.Content.Headers.ContentLength, headResponse.Content.Headers.ContentLength);
            Assert.Empty(await headResponse.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken));
        }
        finally
        {
            await server.DisposeAsync();
        }
    }
}