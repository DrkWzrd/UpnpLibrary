# UpnpLibrary

UPnP (SSDP/UDA) library for .NET 10: device discovery, event subscriptions, and SOAP control points for UPnP 1.0, 1.1, and 2.0.

## Features

- **Discovery** — `UpnpSearchService`: multicast SSDP listening and search requests (`ssdp:all`, device/service targets), boot-id tracking, description caching.
- **Eventing** — `HttpUpnpNotificationListener`: TCP + `System.IO.Pipelines` NOTIFY receiver; subscribe/renew/unsubscribe via `IServiceControlPoint`.
- **Control** — `ServiceControlPoint.GetControlPointAsync(...)`: SOAP action invocations and state variable queries per spec version.

## Usage

```csharp
await using var service = new UpnpSearchService("MyApp", "1.0");
service.DeviceFound += (s, d) => Console.WriteLine(d.FriendlyName);
await service.StartDiscoveryAsync();

IReadOnlyCollection<UpnpDiscoveryResponse> responses =
    await service.SendDiscoveryRequestAsync("ssdp:all");

UpnpDevice device = service.ListedDevices[udn];
UpnpService svc = device.FindService(new Target("urn:upnp-org:service:Power:1"))!;

IServiceControlPoint cp = await ServiceControlPoint.GetControlPointAsync(svc, "MyApp", "1.0");
ActionResponse resp = await cp.SendActionRequestAsync(new QueryAction("urn:upnp-org:service:Power:1", "PowerState"));
```

## Notes

- Pass your own `HttpClient` to `GetControlPointAsync` when possible; a self-created client is disposed with the control point.
- Discovered `LOCATION` URLs are validated (http/https, no loopback/link-local) before fetching.
