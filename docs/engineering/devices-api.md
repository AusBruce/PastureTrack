# Device list and detail

Introduced in PT-013 (FR-007, AC-007.1 to AC-007.4). Both endpoints are read-only and run inside one read snapshot with one clock reading.

## List

`GET /api/v1/devices?page=1&pageSize=25` returns every collar, ordered by identifier ignoring case.

| Parameter | Values | Default |
| --- | --- | --- |
| `page` | 1 to 1,000,000 | 1 |
| `pageSize` | 1 to 100 | 25 |

Anything else is a `400` validation problem naming the parameter. A page past the end is empty. There is no search, filter or sort option.

```json
{
  "items": [
    {
      "id": 1,
      "identifier": "COL-1001",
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

`GET /api/v1/devices/{id}` returns the same fields, `timeZone` and `lastLocation`. An unknown or non-numeric `id` is a `404` problem.

```json
{
  "id": 1,
  "identifier": "COL-1001",
  "livestock": null,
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

## Health

| Field | Rule |
| --- | --- |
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

## Pages

`/devices` keeps `page` and `pageSize` in the address. A collar links to `/devices/{id}` with that query, and the back link rebuilds `/devices` from the values the list understands. The link to the assigned animal drops the query, because it belongs to the device list.

Data does not refresh by itself.

## Tests

- `PastureTrack.Domain.Tests`: the connectivity boundaries.
- `PastureTrack.Api.Tests/DeviceTests.cs`: contracts, assignment history, thresholds, delayed uploads, reconnection, snapshot consistency and agreement with the dashboard.
- `frontend/src/app/features/devices/*.spec.ts`: rendering, missing values, address state, failures and focus.
