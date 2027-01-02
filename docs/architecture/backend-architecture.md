# PastureTrack – Backend, Data and Integration Architecture

Related: [Overview](architecture-overview.md) · [Frontend](frontend-architecture.md) · [Testing](testing-strategy.md) · [Business rules](../product/business-rules.md)

Design. Implemented so far: the API skeleton (PT-004) and the domain model, schema, transaction handling and seed data (PT-008, see [database and seeding](../engineering/database-and-seeding.md)) and the [dashboard counts endpoint](../engineering/dashboard-api.md) (PT-009, PT-010) and the [livestock list and detail](../engineering/livestock-api.md) (PT-011, PT-012) with registration and update (PT-030) and the [device list and detail](../engineering/devices-api.md) (PT-013) with registration and label update (PT-032), and [collar assignment](../engineering/assignments-api.md) (PT-033) with [assignment history](../engineering/assignments-api.md#history) (PT-034) and [livestock archiving](../engineering/livestock-api.md#archiving) (PT-031). Everything else is planned.

## Application structure

```text
PastureTrack.Domain/      # no ASP.NET, EF Core or SignalR; NetTopologySuite only
  Livestock/ Devices/ Paddocks/ Alerts/ Telemetry/
PastureTrack.Api/
  Features/<Feature>/     # endpoint, request and response, handler per use case
  Infrastructure/         # DbContext, mappings, migrations, simulator, hub, logging
```

Dependencies point one way: `Api → Domain`.

| Topic | Decision |
| --- | --- |
| Endpoints | Minimal APIs, one route group per feature |
| Handlers | Plain classes injected into endpoints; one transaction per command |
| Domain | Entities guard their own state. Value objects only where they add rules (identifier, coordinate, boundary, battery level). Pure policies for geofence, battery and offline |
| Application and domain services | A handler coordinates loading and saving; a domain policy decides. No service layer between them |
| Lifetimes | `DbContext` and handlers scoped; policies and `TimeProvider` singleton; background services create a scope per tick |
| Validation | .NET 10 `AddValidation` for request shape (request types in the API project); Domain for rules; database for races |
| Errors | Expected failures return typed results; unexpected ones reach one exception handler. All use Problem Details with a trace ID and no internals |
| Logging | Built-in `ILogger` JSON console output with trace ID and UTC timestamps; no secrets (NFR-009) |
| Async | Use async APIs and pass `CancellationToken` (except to post-commit publishing). SQLite calls still [run synchronously](#asynchronous-calls-and-cancellation) |

| Pattern | Position |
| --- | --- |
| Repository and Unit of Work | Not used: `DbContext` already provides both |
| MediatR | Not used: each handler has one caller |
| CQRS | Light only: reads project to DTOs, writes load entities; one database |
| AutoMapper | Not used: explicit projections |
| FluentValidation | Deferred unless built-in validation proves inadequate |

## Data model

```mermaid
erDiagram
  FARM ||--o{ LIVESTOCK : has
  FARM ||--o{ DEVICE : has
  FARM ||--o{ PADDOCK : has
  LIVESTOCK ||--o{ DEVICE_ASSIGNMENT : wears
  DEVICE ||--o{ DEVICE_ASSIGNMENT : "worn in"
  LIVESTOCK ||--o{ PADDOCK_ASSIGNMENT : "placed by"
  PADDOCK ||--o{ PADDOCK_ASSIGNMENT : holds
  DEVICE ||--o{ TELEMETRY : reports
  LIVESTOCK |o--o{ TELEMETRY : "attributed to"
  LIVESTOCK |o--o{ ALERT : "subject of"
  DEVICE |o--o{ ALERT : "subject of"
  FARM {
    long Id PK
    string Name
    string TimeZoneId
    int LowBatteryPercent
    int OfflineMinutes
    long LiveRevision "live state counter"
    string DataSetId "changes on reseed"
    int Version
  }
  LIVESTOCK {
    long Id PK
    long FarmId FK
    string Identifier
    string NormalisedIdentifier UK
    string Type
    string Name "optional"
    datetime ArchivedAt "optional"
    double LastLatitude "optional"
    double LastLongitude "optional"
    datetime LastLocationRecordedAt "optional"
    bool LocationStale
    long LiveRevision
    int Version
  }
  DEVICE {
    long Id PK
    long FarmId FK
    string DeviceIdentifier
    string NormalisedIdentifier UK
    string Label "optional"
    double LastBatteryPercent "optional"
    double LastLatitude "optional"
    double LastLongitude "optional"
    datetime LastRecordedAt "optional"
    datetime LastReceivedAt "optional"
    int Version
  }
  PADDOCK {
    long Id PK
    long FarmId FK
    string Name
    string BoundaryJson
    datetime RetiredAt "optional, Q8"
    int Version
  }
  DEVICE_ASSIGNMENT {
    long Id PK
    long DeviceId FK
    long LivestockId FK
    datetime StartedAt
    datetime EndedAt "null when active"
  }
  PADDOCK_ASSIGNMENT {
    long Id PK
    long PaddockId FK
    long LivestockId FK
    datetime StartedAt
    datetime EndedAt "null when active"
  }
  TELEMETRY {
    long Id PK
    long DeviceId FK
    long LivestockId FK "optional"
    double Latitude
    double Longitude
    double BatteryPercent
    datetime RecordedAt
    datetime ReceivedAt
  }
  ALERT {
    long Id PK
    string Type
    long LivestockId FK "breach only"
    long DeviceId FK "battery and offline only"
    datetime RaisedAt
    datetime AcknowledgedAt "optional"
    datetime ResolvedAt "optional"
  }
```

| Entity | Purpose and history | Indexes and constraints |
| --- | --- | --- |
| Farm | Timezone and alert thresholds; one row | – |
| Livestock | Animal and latest known location; archived, never deleted | Unique normalised identifier |
| Device | Collar and latest health; never deleted | Unique normalised identifier |
| Paddock | Named boundary; retired rather than deleted if Q8 is approved | Unique name (scope depends on Q8) |
| DeviceAssignment | Which animal wore which collar, and when | Unique `LivestockId` and unique `DeviceId`, each where `EndedAt` is null |
| PaddockAssignment | Expected paddock over time | Unique `LivestockId` where `EndedAt` is null; index `PaddockId` |
| Telemetry | Append-only history, attributed at ingestion | Unique (`DeviceId`, `RecordedAt`); index (`LivestockId`, `RecordedAt`) |
| Alert | One abnormal episode | Exactly one subject. **Two** partial unique indexes: (`Type`, `LivestockId`) and (`Type`, `DeviceId`), each where `ResolvedAt` is null and that subject is set |

Two alert indexes are needed because SQLite treats null values as distinct, so one index over both subject columns would allow duplicates.

### Keys, time and transactions

- **Keys:** `long` surrogate keys; business identifiers are separate and unique.
- **Normalisation:** third normal form, except latest state on Livestock and Device. It is updated in the telemetry transaction and avoids a latest-row-per-animal query on every map load.
- **Assignment periods** are half-open (start included, end excluded), so replacement leaves no gap or overlap. History is never overwritten.
- **Time:** UTC `DateTime` through one global value converter, serialised with `Z`; `TimeProvider` supplies the current time. `DateTimeOffset` is avoided because EF Core cannot translate its ordering or comparison on SQLite.
- **Transactions and concurrency:** see [below](#transactions-and-concurrency).
- **Migrations:** EF Core, added by the ticket that needs them and applied at start-up locally. SQLite rebuilds tables for some changes, so review the generated SQL.
- **Moving to PostgreSQL or SQL Server:** both support partial or filtered indexes. Avoid raw SQLite SQL and regenerate migrations. Consider it if multiple instances or sustained write contention arise.

## Transactions and concurrency

SQLite allows **one writer at a time**. Write-ahead logging (enabled on databases that EF Core creates) lets readers continue during a write; it does not allow parallel writes. The database must be on a local disk.

### Transaction boundaries

- One command or telemetry batch is one transaction: read, check, write, commit.
- Keep it short. Request parsing, simulator work, SignalR publishing and any waiting happen **outside** it.
- Write transactions take the write lock at the start (`BEGIN IMMEDIATE`, the provider's default for a serialisable transaction), so checks cannot be invalidated before the write. PT-008 confirms that EF Core behaves this way.
- Multi-query reads such as the dashboard need a consistent snapshot but must use a **deferred** transaction, or they would take the write lock.
- Publish only after a successful commit.

### Failure handling

| Case | How it is detected | Handling | Retry? | Response |
| --- | --- | --- | --- | --- |
| Business rule violation | Checked inside the transaction | Roll back; explain the rule | No | `409` rule conflict |
| Unique or foreign key violation | SQLite constraint error | Roll back; map the constraint to its rule | No, except as noted below | `409` rule conflict |
| Optimistic concurrency conflict | `Version` mismatch (`DbUpdateConcurrencyException` or the client's stale version) | Roll back; the user reloads and decides | No | `409` version conflict |
| Temporary lock or contention | `SQLITE_BUSY` or `SQLITE_LOCKED` | Roll back and rerun the whole transaction, a bounded number of times | Yes | `503` with `Retry-After` when exhausted |

The two `409` cases use different Problem Details types so that the client can respond correctly.

**Constraint exceptions.** A constraint violation fails the whole `SaveChanges`, including a telemetry batch. Ingestion therefore removes already stored readings, and reads active alerts, inside the transaction before inserting. Because the write lock is held from the first read, PT-016 could not have such a violation for telemetry and wrote no retry for it. Alerts are read under the same lock, so no rerun was written for them either.

### Busy timeout and retries

- `Microsoft.Data.Sqlite` already retries a busy or locked statement until the **command timeout** expires (30 seconds by default), sleeping on the calling thread. This is the effective busy timeout; set it through the connection's default timeout.
- Set it much shorter than the default, so that lock waits and outer retries have a known upper bound.
- The outer retry reruns the **complete** transaction with a new `DbContext`, re-reads and re-validates, and uses backoff with jitter. Never retry a single statement or reuse tracked entities.
- A retried command may then correctly fail a rule.
- If retries are exhausted, nothing is written or published. A user command returns `503`; an ingestion batch is logged. The simulator does not resubmit it: the next report supersedes it (PT-016).
- Timeout, attempt count and backoff values are technical settings chosen and tested in PT-008.

### Asynchronous calls and cancellation

`Microsoft.Data.Sqlite` has **no true asynchronous I/O**: its async methods execute synchronously and block the calling thread. `async` and `await` do not remove or reduce write contention. The code keeps async signatures so that handlers stay provider-neutral, and does not wrap database calls in `Task.Run`. A `CancellationToken` is observed between database calls and cannot be relied on to interrupt a lock wait. Short transactions are the control that matters.

## Telemetry, time and live state

### Times and versions

| Value | Set by | Used for |
| --- | --- | --- |
| `RecordedAt` | Collar (simulator) | Attribution, history order, whether a reading advances current state, location currency (Q3) |
| `ReceivedAt` | Server, on acceptance | Offline detection (BR-007) |
| Assignment `StartedAt` and `EndedAt` | Server | Which animal wore the collar at `RecordedAt` |
| `Version` | Server, on user edits only | Rejecting stale edits. **Not** used to order live updates |
| `LiveRevision` | Server, on any change to live state | Ordering what clients display |

### Processing a reading

1. **Accept or reject.** Reject invalid readings. A reading with the same device and `RecordedAt` as a stored one is a duplicate: the first is kept, a differing payload is logged, and it does not count as received.
2. **Record receipt.** Advance the device's `LastReceivedAt`, however old the reading is.
3. **Attribute.** Use the assignment whose half-open period contains `RecordedAt`. A reading exactly at a changeover belongs to the new assignment. Outside any period, it has no animal. Store the attribution with the reading; it never changes.
4. **Device state.** Update battery and position only if `RecordedAt` is later than the stored value.
5. **Animal state.** Update current position only if the attributing assignment is **still the animal's active one** and `RecordedAt` is later than the stored value. Otherwise the reading is history only.
6. **Alerts.** Evaluate only readings that advanced current state.

So a delayed reading from a collar that has since moved or been removed appears in the correct animal's history without restoring an old current position. The livestock detail view shows the newest reading attributed to the animal (Q13), which such a reading can be; see [livestock detail](../engineering/livestock-api.md#detail).

### Assignment changes and stale locations

| Change | Effect on live state |
| --- | --- |
| Collar replaced | Old readings remain attributed; only the new collar advances the current position |
| Collar removed | Stored last location is kept and no new readings advance it. The detail view shows the animal's own newest reading as stale (Q13). An active breach alert stays until there is evidence of recovery (working decision) |
| Device goes offline | The offline monitor marks the location stale (BR-013) |
| Device reports again | Connectivity returns at once. The stale mark clears only when a **current** location arrives: recorded within the proposed freshness limit (Q3) |

A location is shown as stale if the device is offline when read, or the stored stale mark is set.

### Live state ordering

A single counter, `LiveRevision`, is incremented in every write transaction that changes what a live view shows: an applied reading, an assignment change, a stale transition or an archive. Changed animals are stamped with the new value. Because SQLite serialises writers, revision order matches commit order.

**Atomicity:** the counter increment, the revision stamps and the state changes they describe are committed in the **same transaction**, or not at all. A rolled-back or retried attempt leaves no revision behind, and no other code path changes the counter. Incrementing it does not change any user-edit `Version`.

- A snapshot carries `dataSetId`, `asOfRevision` and each animal's revision, read in one transaction.
- **Events:** apply an animal only if its revision is greater than the one held.
- **Snapshots:** replace an animal if its revision is greater than **or equal to** the one held, because staleness can be derived at read time without a new revision.
- **Removals:** drop a held animal that is absent from a snapshot, unless it is newer than `asOfRevision`. Ignore events at or below `asOfRevision` for absent animals.
- A changed `dataSetId` (for example after a reseed) discards all held state.

GPS timestamps and user-edit versions cannot order these changes: removing a collar or marking a location stale has neither a new reading nor necessarily a user edit.

### Telemetry volume (illustrative)

Hypothetical: 500 collars and 120 bytes per row including indexes. **The intervals are not requirements (Q9), and nothing here sets a retention period (Q6).**

| Hypothetical interval | Rows per second | Rows per day | Storage per day |
| --- | --- | --- | --- |
| 10 seconds | 50 | 4.32 million | about 518 MB |
| 60 seconds | 8.3 | 720,000 | about 86 MB |
| 5 minutes | 1.7 | 144,000 | about 17 MB |

With one transaction per batch the write rate is manageable. Growth is the real constraint.

## REST API

`/api/v1` route prefix with no versioning package; plural nouns; explicit action routes for state changes; OpenAPI generated by the framework.

| Area | Representative endpoints |
| --- | --- |
| Configuration | `GET /config` |
| Dashboard | `GET /dashboard` (all counts from one read transaction) |
| Livestock | `GET /livestock`, `GET /livestock/{id}`, `POST /livestock`, `PUT /livestock/{id}`, `POST /livestock/{id}/archive`, `GET /livestock/{id}/movements?from&to` |
| Devices | `GET /devices`, `GET /devices/{id}`, `POST /devices`, `PUT /devices/{id}` |
| Device assignments | `GET /device-assignments?livestockId` or `?deviceId`, `POST /device-assignments` (explicit `replaceExisting` with `expectedAssignmentId`), `POST /device-assignments/{id}/end` |
| Paddocks | `GET /paddocks`, `GET /paddocks/{id}`, `POST /paddocks`, `PUT /paddocks/{id}`, `DELETE /paddocks/{id}` (retires) |
| Paddock assignments | `POST /paddock-assignments` (one or many animals), `POST /paddock-assignments/end` (many), `POST /paddock-assignments/{id}/end` |
| Map | `GET /map/positions` |
| Alerts | `GET /alerts?type&status&page&pageSize`, `POST /alerts/{id}/acknowledge` |
| Settings | `GET`, `PUT /settings/thresholds` |
| Simulator (operator only) | `GET /simulator`, `POST /simulator/start`, `POST /simulator/stop`, `POST /simulator/scenarios` |

**There is no HTTP telemetry ingestion endpoint.** The simulator calls ingestion in-process, so there is no external write surface. Add one only if external senders are approved.

| Topic | Decision |
| --- | --- |
| Lists | `?search&paddockId&type&sort=-name&page&pageSize`, returning `{items, page, pageSize, totalCount}`. Sort fields are allow-listed and page size capped |
| Status codes | `200`, `201`, `204`; `400` validation with field errors; `403` read-only; `404`; `409` rule conflict or version conflict (distinct types); `500`; `503` temporary database contention |
| Concurrency | `version` in the DTO; `409` if stale |
| Idempotency | Archive and acknowledge are safe to repeat; creates rely on unique constraints |
| TypeScript types | Written by hand per resource; generation from OpenAPI is deferred |

Detailed contracts belong to each feature ticket. Public read-only restrictions are described in the [overview](architecture-overview.md#read-only-enforcement-da-001).

## Real-time monitoring

The simulator is a `BackgroundService` driven by a `PeriodicTimer` with a configurable interval. It passes batches to the same ingestion handler that validates, attributes, persists and evaluates readings. A single application instance is assumed.

| Event (server to client only) | Content | Client action |
| --- | --- | --- |
| `positionsChanged` | One batch per tick: animal, coordinates, recorded time, revision | Apply if the revision is greater |
| `devicesChanged` | Notice only | Reload device data, position snapshot and KPIs, coalesced |
| `alertsChanged` | Notice only | Reload alerts and KPIs, coalesced |

The implemented contracts are in [live updates](../engineering/live-updates.md). The hub broadcasts only and has no client-callable methods.

### Reliability and reconciliation

**REST is authoritative; events are hints that can be lost.** A commit can succeed and its publication fail while the client stays connected, so no reconnection occurs. Publication failures are logged, never rolled back and not replayed. The client recovers by **reconciling**: re-reading its visible data over REST.

| Situation | Client behaviour |
| --- | --- |
| Start-up | Start the connection and buffer events, load the snapshot, then apply newer buffered items |
| Initial connection fails | Load data over REST anyway; show that live updates are unavailable; retry with capped backoff and jitter. Automatic reconnect does not cover a failed first start |
| Connection drops | Show the state; keep retrying with backoff (the default policy gives up after a few attempts); restart if the connection closes |
| Reconnected | Reload the snapshot and visible resources |
| Connected, notification missed | Reconcile periodically, and when the browser tab becomes visible again |
| Disconnected for a long period | The same periodic reconciliation keeps data moving |
| Duplicate or out-of-order event | Position items are filtered by revision; notices only trigger a reload, so repeats are harmless |

**Refresh behaviour**

- Refresh only data on screen; keep the current values visible while reloading.
- One request in flight per resource. A notice arriving meanwhile schedules one further reload, because it may describe a later change.
- A failed refresh keeps the last data, shows that it may be out of date and tries again.
- Never overwrite a form the user is editing.

No Outbox or message broker is used: one instance, simulated data and a periodic re-read are sufficient. The reconciliation interval is configurable, 30 seconds by default. No freshness guarantee is claimed (Q9).

**Ingestion:** duplicates and late readings are handled as described under [processing a reading](#processing-a-reading). For 500 animals, use one message and one state update per batch, redraw only changed markers and create no component per marker.

## Map and geofencing

The implemented reads are described in [farm map](../engineering/map-api.md), and telemetry in [simulator and ingestion](../engineering/telemetry.md). NetTopologySuite validates paddock boundaries (see [paddocks](../engineering/paddocks-api.md)); breach detection is described in [alerts](../engineering/alerts.md).

| Topic | Decision |
| --- | --- |
| Library | Leaflet 1.9. Coordinates in the API are library-neutral, so MapLibre remains possible |
| Markers | SVG icons whose shape and text differ when stale. Measure 500 markers in PT-014 |
| Clustering | Deferred: it hides individual animals |
| Polygon editing | The application's own editor on the Leaflet map, with numbered coordinate fields as the accessible equivalent. PT-018 did not add Geoman: adding and dragging corners needs little code and no new dependency |
| Coordinate order | Named `latitude` and `longitude` everywhere. Conversion to Leaflet (latitude, longitude) and NetTopologySuite (x = longitude, y = latitude) happens in one function on each side |
| Validation | Client and server check range, at least three distinct points and self-intersection; the server is authoritative |
| Tiles | Provider URL and attribution are configuration. OpenStreetMap standard tiles suit light development use, with attribution, no SLA and no bulk download. Confirm the provider before public deployment |
| Breach detection | **Backend only.** The frontend displays results and never recalculates them |

**Calculation:** a point is inside when NetTopologySuite `Covers` it, which includes edges and vertices (BR-009), **or** it lies within 1 × 10⁻⁹ degrees (about 0.1 mm) of the boundary. The tolerance handles floating-point rounding on sloping edges. It is **not** a GPS accuracy allowance, which remains open (Q2). There is no debounce, delay or consecutive-sample rule.

The calculation is planar in degrees. Compared with edges as drawn on the map, the estimated difference is under about 0.5 m on a 5 km edge at Australian latitudes.

## Business rule enforcement

| Rule | Domain | Application (transaction) | Database | Frontend |
| --- | --- | --- | --- | --- |
| BR-001, BR-002 | Normalise identifier | Friendly error | Unique index | Required and format |
| BR-003, BR-004, BR-005 | Period logic | End old, start new | Partial unique index | Show current assignment |
| BR-006, BR-007 | Battery and offline policies | Raise and resolve | – | Display only |
| BR-008, BR-009 | Geofence policy | Raise and resolve | – | Display only |
| BR-010 | Decide from current alert | Same transaction | Partial unique indexes | – |
| BR-011 | – | Count and delete or retire in one transaction | Restricting foreign key | Explain refusal |
| BR-012 | UTC only | `TimeProvider` | UTC converter | Farm-time pipe |
| BR-013 | Never overwrite with invalid or older data | Update latest state | – | Stale marker |
| BR-014 | Separate fields | Acknowledge once | – | Separate status |

## Alert processing

Acknowledgement and resolution are independent: two nullable timestamps, with the displayed status derived from them.

```mermaid
stateDiagram-v2
  [*] --> Open: condition detected
  Open --> Acknowledged: user acknowledges
  Open --> Resolved: condition clears
  Acknowledged --> Resolved: condition clears
  Resolved --> [*]
  note right of Acknowledged
    Open and Acknowledged are both active
  end note
```

| Type | Raise | Resolve |
| --- | --- | --- |
| Low battery | Latest known battery below the threshold | At or above it (no margin, Q4 working decision) |
| Offline | Time since last received exceeds the threshold | Telemetry accepted |
| Boundary breach | Valid, current point not inside the assigned paddock | Valid, current point inside, or animal unassigned |

- **Concurrency:** each evaluation reads the active alert and writes within one transaction. The partial unique indexes are the final guard; see [constraint exceptions](#failure-handling).
- **Offline without telemetry:** the offline monitor checks on a timer. Connectivity shown in the interface is calculated when read, so an alert can lag it by up to one check. The check interval is a technical setting.
- **Current location:** one named policy, `LocationPolicy`, with a proposed, configurable limit of 5 minutes (Q3).
- **Framework-independent tests:** geofence, battery, offline, alert decisions, identifier normalisation, assignment periods and time-based attribution.
