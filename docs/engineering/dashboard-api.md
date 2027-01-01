# Dashboard API

Counts introduced in PT-009 (FR-001); collar health added in PT-010 (FR-002).

## Contract

`GET /api/v1/dashboard` takes no parameters and changes nothing.

`200 OK`, `application/json`. This example is the response for demonstration data at the instant of seeding:

```json
{
  "totalLivestock": 520,
  "activeAlerts": 71,
  "unacknowledgedAlerts": 47,
  "alertsByType": { "boundaryBreach": 6, "lowBattery": 30, "offline": 35 },
  "deviceHealth": {
    "totalDevices": 510, "online": 470, "offline": 35,
    "lowBattery": 30, "awaitingFirstSignal": 5
  }
}
```

A database with no records returns `200` with every value zero. A failure returns `500` as Problem Details with a `traceId` and no internal detail. The OpenAPI document (Development only) describes the operation as `GetDashboard`.

## Aggregation rules

| Field | Counts |
| --- | --- |
| `totalLivestock` | Livestock with no `ArchivedAt` |
| `activeAlerts` | Alerts with no `ResolvedAt`, acknowledged or not (BR-014) |
| `unacknowledgedAlerts` | Active alerts with no `AcknowledgedAt` |
| `alertsByType` | Active alerts by type; a type with none is `0` |

## Collar health

`deviceHealth` describes every collar now, assigned or not, from the latest values held on the collar. The server reads its clock (`TimeProvider`) once per request and compares every collar with the same cutoff: that time less the farm's `OfflineMinutes` (default 15).

| Field | Counts |
| --- | --- |
| `totalDevices` | All collars |
| `online` | Last received at or after the cutoff. Exactly 15 minutes of silence is online (BR-007) |
| `offline` | Last received before the cutoff; or never received, and the current assignment started before the cutoff (A7) |
| `awaitingFirstSignal` | Never received, and either unassigned or assigned no longer ago than the threshold (Q17) |
| `lowBattery` | Last known battery below the farm's `LowBatteryPercent` (default 20). Exactly 20% is not low; an unknown level is not low (BR-006) |

- `online + offline + awaitingFirstSignal = totalDevices`. `lowBattery` overlaps them: an offline collar keeps its last known level.
- Connectivity uses the time the server received a reading, never the time the collar recorded it (A6).
- An ended assignment has no effect.
- The application does no threshold arithmetic of its own; it shows these values.

### Why collar health and alert counts differ

`deviceHealth` is calculated at each request. Alert counts are stored records, and nothing raises or resolves them yet ([the simulator](telemetry.md) produces readings, and alert processing is Sprint 6). Fifteen minutes after seeding, for example, every reporting collar is offline while the stored offline alerts still number 35. The dashboard reports both as they are.

- One database holds one farm, so there is no farm filter.
- Alert counts come from stored alerts, which are fixed seed examples until alert processing exists (Sprint 6).

## Consistency

The handler runs its queries inside one **deferred** transaction: a livestock count, one grouped alert count, the farm thresholds, one aggregate over `Devices` and, only if some collar has never reported, a count of those overdue. Telemetry is not read. All see the same snapshot (AC-001.2), and the read does not take SQLite's write lock. Records are not loaded into memory.

## In the application

The development server forwards `/api` to `http://localhost:5228` (`frontend/proxy.conf.json`), so the application uses a relative address. A production deployment must serve the API under the same origin or add its own forwarding; that is planned with PT-027.

The dashboard makes one request each time it is opened and does not poll. After a failure it shows no figures, only a Retry button.

## Checking the figures

With the API running, compare its response with the database (from `backend/`):

```bash
curl -s http://localhost:5228/api/v1/dashboard
sqlite3 src/PastureTrack.Api/App_Data/pasturetrack.db "
SELECT COUNT(*) FROM Livestock WHERE ArchivedAt IS NULL;
SELECT Type, COUNT(*), SUM(AcknowledgedAt IS NULL) FROM Alerts WHERE ResolvedAt IS NULL GROUP BY Type;
SELECT COUNT(*),
  SUM(COALESCE(LastReceivedAt >= datetime('now', '-15 minutes'), 0)) AS online,
  SUM(LastReceivedAt IS NULL) AS never_reported,
  SUM(COALESCE(LastBatteryPercent < 20, 0)) AS low_battery
FROM Devices;"
```

Collar health depends on the time of the request, so run both together. The query uses the default thresholds.

Automated tests are in `DashboardTests.cs` and `DeviceHealthTests.cs` (API, with a controlled clock) and `dashboard-page.spec.ts` (frontend).
