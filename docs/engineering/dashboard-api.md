# Dashboard API

Introduced in PT-009 (FR-001). Device health (FR-002) is not part of it; PT-010 adds that.

## Contract

`GET /api/v1/dashboard` takes no parameters and changes nothing.

`200 OK`, `application/json`. This example is the response for freshly seeded demonstration data:

```json
{
  "totalLivestock": 520,
  "activeAlerts": 71,
  "unacknowledgedAlerts": 47,
  "alertsByType": { "boundaryBreach": 6, "lowBattery": 30, "offline": 35 }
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

- One database holds one farm, so there is no farm filter.
- Alert counts come from stored alerts, which are fixed seed examples until alert processing exists (Sprint 6). They do not change as collars age, so `offline` is an alert count and not the number of collars that are offline now.

## Consistency

The handler runs two aggregate queries (a livestock count and one grouped alert count) inside one **deferred** transaction. Both see the same snapshot (AC-001.2), and the read does not take SQLite's write lock. Records are not loaded into memory.

## In the application

The development server forwards `/api` to `http://localhost:5228` (`frontend/proxy.conf.json`), so the application uses a relative address. A production deployment must serve the API under the same origin or add its own forwarding; that is planned with PT-027.

The dashboard makes one request each time it is opened and does not poll. After a failure it shows no figures, only a Retry button.

## Checking the figures

With the API running, compare its response with the database (from `backend/`):

```bash
curl -s http://localhost:5228/api/v1/dashboard
sqlite3 src/PastureTrack.Api/App_Data/pasturetrack.db "
SELECT COUNT(*) FROM Livestock WHERE ArchivedAt IS NULL;
SELECT Type, COUNT(*), SUM(AcknowledgedAt IS NULL) FROM Alerts WHERE ResolvedAt IS NULL GROUP BY Type;"
```

Automated tests are in `DashboardTests.cs` (API) and `dashboard-page.spec.ts` (frontend).
