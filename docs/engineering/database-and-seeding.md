# PastureTrack – Database and Seed Data

Related: [Backend architecture](../architecture/backend-architecture.md#data-model) · [Business rules](../product/business-rules.md) · [Testing strategy](../architecture/testing-strategy.md)

SQLite through EF Core 10, introduced in PT-008. All data is synthetic; Willow Creek Farm does not exist.

## Schema

```mermaid
erDiagram
  Farms ||--o{ Livestock : has
  Farms ||--o{ Devices : has
  Farms ||--o{ Paddocks : has
  Livestock ||--o{ DeviceAssignments : wears
  Devices ||--o{ DeviceAssignments : "worn in"
  Livestock ||--o{ PaddockAssignments : "placed by"
  Paddocks ||--o{ PaddockAssignments : holds
  Devices ||--o{ Telemetry : reports
  Livestock |o--o{ Telemetry : "attributed to"
  Livestock |o--o{ Alerts : "subject of a breach"
  Devices |o--o{ Alerts : "subject of battery or offline"
```

- Keys are `long` surrogates. Business identifiers are stored as entered (trimmed) and in an upper-case form that must be unique.
- Every foreign key restricts deletion, so history cannot be removed by cascade.
- Times are UTC. A converter refuses anything else and reads values back as UTC.
- Assignment periods are half-open: the start is included, the end is not.
- Latest position and health are kept on `Livestock` and `Devices`, updated with the reading that changes them.
- Paddock boundaries are a JSON array of `latitude` and `longitude` vertices.
- Livestock types are `Cattle` or `Sheep` (decides open question Q15), enforced by a check constraint.
- A paddock is retired by setting `RetiredAt`, never deleted (Q8, as proposed). The `PaddockRetirement` migration adds that one nullable column, which keeps all existing data; it runs at startup in `Development`. To go back, stop the API and restore a copy of the database file taken beforehand.

## Constraints and business rules

| Rule | Enforcement |
| --- | --- |
| BR-001 unique livestock identifier | Unique index on `NormalisedIdentifier`, archived animals included |
| BR-002 unique device identifier | Unique index on `NormalisedIdentifier` |
| BR-003 one active collar per animal | Unique `LivestockId` where `EndedAt IS NULL` |
| BR-004 one active animal per collar | Unique `DeviceId` where `EndedAt IS NULL` |
| BR-005 one active paddock per animal | Unique `LivestockId` on `PaddockAssignments` where `EndedAt IS NULL` |
| BR-010 (structure only) | Unique (`Type`, subject) where `ResolvedAt IS NULL`, one index per subject column |

Also: unique (`DeviceId`, `RecordedAt`) on telemetry, unique paddock name per farm ignoring case, one subject of the right kind per alert, and range checks on coordinates, battery and periods.

### Transactions

`SqliteTransactionRunner` runs one write as one transaction. EF Core's default transaction is `BEGIN IMMEDIATE` on SQLite, which the tests confirm, so a check made inside it still holds when the write happens. The busy timeout is 2 seconds. Lock contention is retried up to three times as a whole transaction with jittered backoff, then raises `DatabaseBusyException`. Rule violations are never retried. Foreign keys are enforced and the database uses write-ahead logging.

## Local setup

Run from `backend/`. The database is `src/PastureTrack.Api/App_Data/pasturetrack.db`, which Git ignores.

```bash
dotnet run --project src/PastureTrack.Api -- seed   # create, migrate and seed
dotnet run --project src/PastureTrack.Api           # run the API
```

In `Development`, starting the API applies pending migrations but never seeds. `seed` is a command, not an endpoint; it refuses to run outside `Development`, and changes nothing if the database already holds a farm, animal or collar.

Use another file with the `Database__Path` environment variable (relative paths are relative to the API project).

### Migrations

```bash
dotnet tool restore
dotnet ef database update --project src/PastureTrack.Api
dotnet ef migrations add <Name> --project src/PastureTrack.Api --output-dir Infrastructure/Persistence/Migrations
dotnet ef migrations script --project src/PastureTrack.Api   # review the SQL
```

The first migration is `InitialSchema`. SQLite rebuilds a table for some changes, so review the SQL of each new one.

### Fresh demonstration data

Times are relative to the moment of seeding and are never refreshed. **All reporting collars are offline 15 minutes after seeding** unless the [simulator](telemetry.md#simulator) is started; it is stopped by default and its readings are kept unless a [retention period](telemetry.md#retention) is set. To start again, stop the API and keep the old files aside, then seed:

```bash
cd src/PastureTrack.Api
mv App_Data "App_Data.$(date +%Y%m%d-%H%M%S)"   # nothing is deleted
cd ../..
dotnet run --project src/PastureTrack.Api -- seed
```

Git ignores the database files inside the renamed folder.

## Seeded data

Quantities are fixed by a constant random seed; only times and `DataSetId` differ between runs.

| Record | Count |
| --- | --- |
| Livestock | 532: 520 active (312 cattle, 208 sheep) and 12 archived |
| Collars | 510: 490 worn, 20 unassigned (15 reporting, 5 never reported) |
| Paddocks | 8, adjoining and not overlapping |
| Collar assignments | 490 active, 72 ended |
| Paddock assignments | 500 active, 12 ended; 20 animals have none |
| Telemetry | 5,555 readings, 5 minutes apart, ending at most 3 hours before seeding |
| Alerts | 83: 71 unresolved (35 offline, 30 low battery, 6 breach; 24 acknowledged) and 12 resolved |

At the seeding instant 470 collars are online, 35 offline, 5 awaiting their first signal and 30 low on battery. The dashboard calculates these at each request, so the five at exactly 15 minutes count as offline from the next moment (465 online, 40 offline), and the rest follow as they age. Five report exactly 15 minutes ago (online) and five exactly 20 percent (not low). Sixty collars changed hands 30 minutes before seeding, so their history belongs to two animals. Six animals are outside their paddock, each with a breach alert.

### Measurements

One run on the developer's Mac, .NET SDK 10.0.405: migration 436 ms, seeding 1,010 ms, database file 1.17 MiB. These are observations, not targets.

## Verification queries

```bash
sqlite3 -header -column src/PastureTrack.Api/App_Data/pasturetrack.db
```

```sql
-- Livestock totals
SELECT Type, SUM(ArchivedAt IS NULL) AS Active, SUM(ArchivedAt IS NOT NULL) AS Archived FROM Livestock GROUP BY Type;

-- Animals per paddock
SELECT p.Name, COUNT(a.Id) AS Animals FROM Paddocks p
LEFT JOIN PaddockAssignments a ON a.PaddockId = p.Id AND a.EndedAt IS NULL
GROUP BY p.Id ORDER BY p.Name;

-- Unassigned collars
SELECT COUNT(*) AS Unassigned FROM Devices d
WHERE NOT EXISTS (SELECT 1 FROM DeviceAssignments a WHERE a.DeviceId = d.Id AND a.EndedAt IS NULL);

-- Active and historical collar assignments
SELECT SUM(EndedAt IS NULL) AS Active, SUM(EndedAt IS NOT NULL) AS Historical FROM DeviceAssignments;

-- Duplicate active assignments (expect no rows)
SELECT 'collar per animal' AS Rule, LivestockId AS Id FROM DeviceAssignments WHERE EndedAt IS NULL GROUP BY LivestockId HAVING COUNT(*) > 1
UNION ALL SELECT 'animal per collar', DeviceId FROM DeviceAssignments WHERE EndedAt IS NULL GROUP BY DeviceId HAVING COUNT(*) > 1
UNION ALL SELECT 'paddock per animal', LivestockId FROM PaddockAssignments WHERE EndedAt IS NULL GROUP BY LivestockId HAVING COUNT(*) > 1;

-- Latest telemetry per device (first five)
SELECT d.DeviceIdentifier, t.RecordedAt, t.BatteryPercent FROM Devices d
JOIN Telemetry t ON t.DeviceId = d.Id
WHERE t.RecordedAt = (SELECT MAX(RecordedAt) FROM Telemetry WHERE DeviceId = d.Id)
ORDER BY d.DeviceIdentifier LIMIT 5;
```

## Known limitations

- Endpoints change only livestock (PT-030) and collar (PT-032) records and [collar assignments](assignments-api.md) (PT-033), and only in `Development`. [Archiving an animal](livestock-api.md#archiving) (PT-031) also ends its paddock assignment and resolves its own alerts. Paddocks, paddock assignments, telemetry and [alerts](alerts.md) change as described in their own documents.
- Seeded alerts are judged like any other once the application runs (see [alerts](alerts.md#seeded-data)).
- Boundaries are checked for self-intersection when a [paddock is saved](paddocks-api.md#boundaries), not by the database.
- One farm is assumed. The schema does not stop an assignment joining records of different farms.
- Overlapping ended assignment periods are not prevented by the database, only active duplicates.
