# Live updates

Implemented by PT-023 (FR-014), following [ADR 0005](../architecture/decisions/0005-realtime-signalr.md): SignalR says that something changed, and the REST API says what it is now.

## Hub

`/hubs/monitoring`, server to client only. `MonitoringHub` declares no callable method, and connecting or leaving changes nothing. There is one application instance and no backplane.

| Message | When | Payload (`version` 1) |
| --- | --- | --- |
| `positionsChanged` | Animals moved | `version`, `dataSetId`, `revision`, `positions`: `id`, `latitude`, `longitude`, `recordedAt`, `isStale`, `revision` |
| `devicesChanged` | A collar, assignment, animal, paddock or threshold changed | `version`, `dataSetId`, `revision` |
| `alertsChanged` | An alert was raised, acknowledged or resolved | `version`, `dataSetId`, `revision` |

`dataSetId` and `revision` are `null` if the change did not read the farm, as for a label edit. A client ignores a `version` it does not know.

Changes are gathered as each transaction saves and published only after it commits; a rolled-back or no-change transaction publishes nothing. Publishing is not awaited and a failure is logged, never retried and never affects the write.

Positions are batched per ingestion batch. The simulator sends 250 readings at a time, so about 500 animals arrive as two messages of about 32 KB each.

## Client

One root service, `core/live-updates.ts`, owns the connection. The SignalR library is loaded on demand, outside the initial bundle.

| State | Shown as | Meaning |
| --- | --- | --- |
| `connecting` | Connecting | First attempt |
| `connected` | Live | Connected |
| `reconnecting` | Reconnecting | Dropped; up to four automatic attempts |
| `disconnected` | Not live | Retrying with capped exponential backoff and jitter, up to 30 seconds apart, and at once when a hidden page is shown again |

A failed first connection is retried the same way. Only one attempt runs at a time.

A page hidden for five minutes lets its connection go and stops retrying, so that a forgotten tab does not keep a host that scales to zero awake. It shows `Not live`, and connects and reads again when it is shown.

### Reconciliation

A notice can be lost while the connection looks healthy, so visible data is also read again:

- on connecting and reconnecting;
- when the page becomes visible;
- every `Monitoring:ReconcileSeconds` (30, 10 to 600, served by `GET /api/v1/config`), connected or not.

Nothing is read while the page is hidden. Notices arriving within 250 ms cause one read. One read per resource is in flight, with one more after it if something changed meanwhile. A read is discarded if the resource loaded or was set since it was asked for, or if the address moved on. A failed read keeps what is shown and says it may be out of date.

Refreshed: dashboard, alerts, livestock list and detail, collar list and detail, and the map (which also keeps its own `refreshSeconds` read). **Not** refreshed: forms, so typing is never overwritten, and the paddock, assignment, history and settings pages.

### Ordering

The map applies an announced position only if its `revision` is greater than the one held for that animal. A newer position already held survives an older snapshot. An unknown animal or a different `dataSetId` causes a fresh read, and a snapshot of other data replaces everything held.

## Read-only mode

The hub works in read-only mode: it accepts no command. The read-only guard exempts exactly `POST /hubs/monitoring/negotiate`, `POST /hubs/monitoring` and `DELETE /hubs/monitoring` (see [read-only enforcement](../architecture/architecture-overview.md#read-only-enforcement-da-001)).

The development server forwards `/hubs`, including WebSockets (`frontend/proxy.conf.json`).

## Testing

- `LiveUpdateTests` connects a real SignalR client to the test server.
- `live-updates.spec.ts`, `live-refresh.spec.ts` and `live-positions.spec.ts` use `testing/fake-hub.ts` and fake timers.

## Measurements

On an 8 GB, 8 core Mac, Release build, other programs running:

| Measure | Result |
| --- | --- |
| Simulator command sent to `positionsChanged` received | median 4 ms, p95 7 ms (first 95 ms) |
| Simulator command to the new alert row in a browser | 0.2 to 0.8 s over five runs, including the 250 ms wait |
| Reads in 30 s with the simulator reporting every 5 s | Dashboard, lists and animal detail 9; alerts 3; map 13 position reads |
| Reads of the alert list in 30 idle seconds, reconciling every 10 s | 2 or 3 |

These are measurements, not a latency target: none is approved (Q9).
