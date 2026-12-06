# UpnpLibrary

A .NET library for implementing and interacting with UPnP (Universal Plug and Play) devices, built for `net11.0`.

It covers the full UPnP stack:

- **Discovery** — SSDP search and advertisement handling (UPnP 1.0, 1.1, and 2.0 message builders)
- **Device server** — serves a device description, control points, and event subscriptions over HTTP
- **Control points** — invoke SCP actions on remote services (1.0, 1.1, and 2.0 variants)
- **Eventing** — subscribe to and receive `NOTIFY` event notifications, and send them as a device

## Installation

```powershell
Install-Package UpnpLibrary
```

## Usage

### Discovering devices

```csharp
using UpnpLibrary;
using UpnpLibrary.Uda.Common;

await using var search = new UpnpSearchService("MyApp", "1.0.0");
search.DeviceFound += (sender, device) => Console.WriteLine(device.FriendlyName);
search.ServiceFound += (sender, service) => Console.WriteLine(service.ServiceType);

await search.StartDiscoveryAsync(TimeSpan.FromSeconds(5));
```

### Running a UPnP device server

```csharp
using UpnpLibrary;
using UpnpLibrary.Server;
using UpnpLibrary.Uda.Common;
using UpnpLibrary.Uda.Common.Control.Responses;

UpnpDescription description = /* build your device description */;

var server = new UpnpDeviceServer(
    port: 8080,
    host: "localhost",
    description: description,
    actionHandler: (service, action) => Task.FromResult<ActionResponseContent>(
        new ActionResponseContent(action, ActionResponseContent.ResponseType.Success, null)));

await server.StartAsync();
// ... serve requests ...
await server.DisposeAsync();
```

### Invoking an action on a remote service

```csharp
using UpnpLibrary.ControlPoints;
using UpnpLibrary.Uda.Common.Control.Actions;

var controlPoint = new ServiceControlPoint1_0(
    service,
    service.Definition,
    HttpClient.Default,
    "MyApp", "1.0.0");

ActionResponse response = await controlPoint.SendActionRequestAsync(
    new UdaAction(service.ServiceType, "GetTarget", new Dictionary<string, object> { ["InstanceID"] = 0 }));
```

### Subscribing to events

```csharp
using UpnpLibrary;

var listener = new HttpUpnpNotificationListener(localInterface);
listener.NotificationReceived += (sender, message) =>
    Console.WriteLine($"{message.SuscriptionIdentifier}: {message.PropertySet}");

UpnpEventSuscriptionResponse sub =
    await controlPoint.SendSubscriptionRequestAsync(listener, TimeSpan.FromMinutes(30));

listener.NotificationReceived += (sender, message) =>
    Console.WriteLine($"{message.SuscriptionIdentifier}: {message.PropertySet}");
```

As a device, send events to subscribers through the event server exposed by `UpnpDeviceServer`:

```csharp
int notified = await server.Events.SendEventAsync(
    service, new Dictionary<string, string> { ["LastChanged"] = DateTime.UtcNow.ToString() });
```

## Project layout

| Path | Contents |
| --- | --- |
| `UpnpLibrary/` | Discovery (`UpnpSearchService`) and the event notification listener |
| `UpnpLibrary/ControlPoints/` | SCP clients for UPnP 1.0, 1.1, and 2.0 |
| `UpnpLibrary/Server/` | Device server, SSDP advertisement server, and event server |
| `UpnpLibrary/Uda/` | UDA message builders, parsing utilities, and the common data model (`Common/`) |
| `tests/UpnpLibrary.Tests/` | MSTest test suite |

## Requirements

- .NET 11.0 (`net11.0`)
- No native dependencies
