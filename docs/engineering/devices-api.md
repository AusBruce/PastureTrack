# Devices

The list and detail views were introduced in PT-013 (FR-007, AC-007.1 to AC-007.4), and registration and label editing in PT-032 (FR-021). Both `GET` endpoints change nothing and run inside one read snapshot with one clock reading.

## List

`GET /api/v1/devices?page=1&pageSize=25` returns every collar, ordered by identifier ignoring case.

| Parameter | Values | Default |
| --- | --- | --- |
| `page` | 1 to 1,000,000 | 1 |
| `pageSize` | 1 to 100 | 25 |
| `search` | Part of the device ID or label, ignoring case; 1 to 100 characters | none |
| `assignment` | `Unassigned` or `Assigned` | both |

Anything else is a `400` validation problem naming the parameter. A page past the end is empty. `totalCount` counts the matches. There is no sort option.

```json
{
  "items": [
    {
      "id": 1,
      "identifier": "COL-1001",
      "label": "Red strap",
      "livestock": { "id": 1, "identifier": "LV-0001", "name": "Willow 1" },
      "batteryPercent": 82,
      "isLowBattery": false,
      "connectivity": "Online",
      "lastReceivedAt": "2026-12-31T00:00:00Z"
    }
  ],
  "page": 1,
  "pageSize": 25,
  "totalCount": 510,
  "timeZone": "Australia/Melbourne"
}
```

## Detail

`GET /api/v1/devices/{id}` returns the same fields, `version`, `timeZone`, `lastLocation` and `assignmentId` (the active [assignment](assignments-api.md), or `null`). An unknown or non-numeric `id` is a `404` problem.

```json
{
  "id": 1,
  "identifier": "COL-1001",
  "label": null,
  "version": 0,
  "livestock": null,
  "assignmentId": null,
  "batteryPercent": 82,
  "isLowBattery": false,
  "connectivity": "Online",
  "lastReceivedAt": "2026-12-31T00:00:00Z",
  "lastLocation": {
    "latitude": -36.709341,
    "longitude": 144.203157,
    "recordedAt": "2026-12-30T22:00:00Z",
    "freshness": "Unknown"
  },
  "timeZone": "Australia/Melbourne"
}
```

## Fields and health

| Field | Rule |
| --- | --- |
| `label` | The farm's own description, or `null`. Several collars may share one |
| `livestock` | The wearer in the active assignment only. `null` means unassigned (AC-007.2) |
| `connectivity` | `Offline` when the last receipt is older than the farm's threshold; exactly 15:00 is `Online` (BR-007) |
| `batteryPercent` | Last known level, or `null`. Zero is a reading |
| `isLowBattery` | Below the farm's threshold; exactly 20% is not low, unknown is not low (BR-006) |
| `lastReceivedAt` | Server receipt time, not GPS time |

A collar that has never reported is `AwaitingFirstSignal` when unassigned, or assigned for no longer than the threshold. Assigned for longer, it is `Offline` (A7, Q17); `lastReceivedAt` stays `null`, and the page says that no first signal has arrived. The dashboard counts use the same rules.

## Device location and freshness

`lastLocation` is where the **collar** last reported from, whoever wore it then. It is not the current animal's location; the [livestock detail view](livestock-api.md) shows that, from the animal's own telemetry.

It is read from the position cached on the device, which only a newer recording replaces, so a delayed or out-of-order upload moves `lastReceivedAt` but not the position. This relies on ingestion (PT-016) updating the cache in the same transaction as the reading.

Freshness is separate from connectivity.

| `freshness` | When |
| --- | --- |
| `Stale` | The collar is offline (AC-007.4); or it has been offline since it sent this position, although it has since uploaded older readings (BR-013); or this reading is an animal's stored position and is marked stale |
| `Unknown` | Otherwise. The recording time is shown so that it can be judged |

No position is reported as current: how recent that must be is undecided (Q3).

A newer recording replaces the position and so ends the marking. The silence is worked out from the receipt times of stored readings, with the farm's offline threshold; nothing extra is stored.

### Limitations

- No position is ever shown as current, so what a newer one becomes is `Unknown` until Q3 is decided.
- Silence is judged with the threshold in force now, and only from stored readings. Ingestion (PT-016) must store every accepted reading; if old readings were ever removed, a position could be marked stale or lose its mark wrongly.

## Registration and editing

### Availability

As for livestock: `POST` and `PUT` exist only in `Development` with `ReadOnly:Enabled` set to `false`, and otherwise answer `405` (see [livestock](livestock-api.md#availability)). `GET /api/v1/capabilities` reports `deviceWrites`, and the application offers a change only after a `true`.

### Contract

`POST /api/v1/devices` registers a collar.

```json
{ "identifier": " COL-2001 ", "label": "Spare, red strap" }
```

`201` with `Location: /api/v1/devices/511`:

```json
{ "id": 511, "identifier": "COL-2001", "label": "Spare, red strap", "version": 0 }
```

`PUT /api/v1/devices/{id}` replaces the label. A missing, `null` or blank `label` clears it. `version` is the one last read.

```json
{ "label": "North mob", "version": 0 }
```

`200` with the same shape as above.

| Field | Rule |
| --- | --- |
| `identifier` | Registration only. Required, 1 to 50 characters without outer spaces, unique ignoring case (BR-002). Stored as typed, without outer spaces. Any value in a `PUT` is refused, because telemetry is attributed by it |
| `label` | Optional, up to 100 characters without outer spaces |
| `version` | Update only. Required, the number last read |

| Status | When | Problem `type` |
| --- | --- | --- |
| `400` | A field is invalid, with `errors` per field. A body that cannot be read has no `errors` | default |
| `404` | Unknown collar | default |
| `409` | Identifier in use, with `errors.identifier` and `existingDeviceId` | `urn:pasturetrack:problem:duplicate-identifier` |
| `409` | `version` is not the current one | `urn:pasturetrack:problem:version-conflict` |
| `409` | Registration before a farm exists | `urn:pasturetrack:problem:farm-missing` |
| `503` | The database stayed locked through every attempt; `Retry-After: 1`. Nothing was written | `urn:pasturetrack:problem:database-busy` |

`existingDeviceId` is the key of the collar that has the identifier, so that the user can be taken to it.

### Who owns what

| Data | Changed by |
| --- | --- |
| Identifier | Registration, once |
| Label | Registration and editing |
| Battery, position, recording and receipt times | Telemetry only (AC-021.4) |
| Connectivity, low battery, freshness | Nobody: worked out when read |
| Wearer and assignment history | [Assignment](assignments-api.md) |

The requests have no members for telemetry or assignment, so such values in a body are ignored, like any unknown member. A new collar has no battery level, position or times and no wearer. It is therefore `AwaitingFirstSignal`: it adds one to the dashboard's total and awaiting counts, and nothing to online, offline or low battery.

### Uniqueness and concurrency

- Writes use the same `BEGIN IMMEDIATE` transactions as [livestock](livestock-api.md#uniqueness-and-concurrency). The unique index alone decides whether an identifier is free; the existing collar is looked up only after it has refused.
- `version` is compared inside the write lock before anything else is decided. A stale version is refused even when the label sent matches the saved one.
- `version` counts label changes. Telemetry and assignments never move it, so a reading that arrives during an edit causes no conflict, and an edit writes only the label and version, so the reading is kept.
- **For ingestion (PT-016).** `Version` is an EF Core concurrency token, so every update of a `Devices` row checks it. Ingestion must load and save the collar inside `SqliteTransactionRunner`; outside it, a label edit in between would make the update fail.
- `LiveRevision` does not move. No migration was needed.

### Limitations

- A mistyped identifier cannot be corrected, and the collar cannot be removed (Q12). It stays in the totals as awaiting its first signal.
- There are no idempotency keys and no warning about leaving a form with unsaved changes.

## Pages

| Route | Page |
| --- | --- |
| `/devices` | List. A label is a second line under the ID |
| `/devices/new` | Register, reached from the list |
| `/devices/{id}` | Detail |
| `/devices/{id}/edit` | Edit label, reached from the detail page |

`/devices` keeps `page` and `pageSize` in the address. A collar links to `/devices/{id}` with that query, and the back link rebuilds `/devices` from the values the list understands. The link to the assigned animal drops the query, because it belongs to the device list.

The forms keep that query too. A successful save opens the collar's page, replacing the form in history, and says so once.

They behave as the [livestock forms](livestock-api.md#in-the-application-2) do: a write is never repeated automatically, further submits are ignored while one is out, entries are kept after every failure, and an unconfirmed write is reported as possibly saved. Registering again after one leads to the saved collar. On a version conflict the page shows the saved label and version, and the user takes the saved label or saves their own over the version shown.

Data does not refresh by itself.

## Tests

- `PastureTrack.Domain.Tests`: the connectivity boundaries.
- `PastureTrack.Api.Tests/DeviceTests.cs`: contracts, assignment history, thresholds, delayed uploads, reconnection, snapshot consistency and agreement with the dashboard.
- `PastureTrack.Api.Tests/DeviceCommandTests.cs`: registration, validation, duplicates, prohibited fields, simultaneous writes and edits around telemetry and assignments.
- `frontend/src/app/features/devices/*.spec.ts`: rendering, missing values, address state, forms, conflicts, failures and focus.
