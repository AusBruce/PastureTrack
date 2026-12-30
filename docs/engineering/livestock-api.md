# Livestock list and detail

The list was introduced in PT-011 (FR-005, FR-006) and the detail view in PT-012 (AC-005.2 to AC-005.4).

## Contract

`GET /api/v1/livestock` changes nothing. It returns animals that are not archived.

| Parameter | Values | Default |
| --- | --- | --- |
| `search` | Part of an identifier or name, up to 100 characters | none |
| `paddockId` | A paddock key | none |
| `type` | `Cattle`, `Sheep` | none |
| `collarStatus` | `Online`, `Offline`, `AwaitingFirstSignal`, `Unassigned` | none |
| `alertState` | `Active`, `None` | none |
| `sort` | `identifier`, `name`, `paddock`; prefix `-` to reverse | `identifier` |
| `page` | 1 to 1,000,000 | 1 |
| `pageSize` | 1 to 100 | 25 |

Names of values ignore case and a blank parameter is the same as none. Anything else is `400` Problem Details with an `errors` entry per field. An unknown `paddockId` matches nothing.

```json
{
  "items": [
    {
      "id": 1,
      "identifier": "LV-0001",
      "name": "Willow 1",
      "type": "Cattle",
      "paddockId": 4,
      "paddockName": "North Ridge",
      "collarIdentifier": "COL-1001",
      "collarStatus": "Online",
      "activeAlertCount": 0
    }
  ],
  "page": 1,
  "pageSize": 25,
  "totalCount": 520
}
```

`totalCount` counts every match, not just the page. A page past the end has no items and the same `totalCount`.

`GET /api/v1/paddocks` returns `[{ "id", "name" }]` ordered by name, for the paddock filter.

## Rules

- **Current assignments only.** Ended collar and paddock assignments are ignored, so an animal appears once.
- **Collar status** follows the dashboard's rules (BR-007, A7, Q17) with the farm's threshold and one clock reading per request. It describes worn collars, so these counts differ from the dashboard's collar cards, which include unassigned collars.
- **Active alerts** are unresolved alerts **about the animal**: today, boundary breaches. Low battery and offline alerts are about collars and are not counted against the animal wearing one, so a previous wearer's history never moves. This is an interpretation of the data model, open to revision.
- **Search** matches part of the text, with no wildcards, and ignores case for accented letters as well as ASCII. SQLite's own functions fold ASCII only, so the application registers `pt_fold` on each connection; it exists only there, not in the `sqlite3` shell.
- **Sorting** ignores the case of names, by the same folding. Missing names and paddocks come last in both directions; ties are ordered by identifier. Text is compared character by character, so `Willow 10` comes before `Willow 2`, and accented letters come after `Z`.

The handler counts and reads the page in one deferred transaction, and filters, sorts and pages in SQL using the existing indexes.

## In the application

The address holds the query, for example `/livestock?search=CT&type=Cattle&sort=-name&page=2`. Defaults are left out and values that are not understood are removed.

- Search applies 300 ms after typing stops and replaces the history entry. Filters, sorting and paging apply at once and add one.
- Changing the search, a filter, the sort or the page size returns to page 1.
- A newer query cancels the request for an older one.
- A page past the end moves to the last page.
- If only the paddock list fails, the animals still show and the paddock filter offers its own retry.
- From 768 px the list is a table with sortable headers; below that it is cards, with filters and sorting behind a button.

## Performance (NFR-005)

Measured in PT-011 on the seeded database (520 active animals), Release build on the developer's Mac, 50 sequential requests per case straight to the API: medians 2.1 to 4.6 ms, slowest single request 68 ms. In the application a search also waits the 300 ms debounce. These figures are from one machine, not a benchmark.

Tests: `LivestockListTests.cs`, `livestock-query.spec.ts`, `livestock-page.spec.ts`.

## Detail

`GET /api/v1/livestock/{id}` changes nothing. `id` is the key that the list returns.

```json
{
  "id": 1,
  "identifier": "LV-0001",
  "name": "Willow 1",
  "type": "Cattle",
  "archivedAt": null,
  "timeZone": "Australia/Melbourne",
  "paddock": { "id": 4, "name": "North Ridge" },
  "collar": {
    "id": 1,
    "identifier": "COL-1001",
    "status": "Online",
    "batteryPercent": 82,
    "lastReceivedAt": "2026-12-30T12:03:00Z"
  },
  "lastLocation": {
    "latitude": -36.701212,
    "longitude": 144.205725,
    "recordedAt": "2026-12-30T12:03:00Z",
    "isStale": false
  },
  "activeAlerts": [
    { "id": 9, "type": "BoundaryBreach", "raisedAt": "2026-12-30T11:59:00Z", "acknowledgedAt": null }
  ]
}
```

The values are illustrative.

| Case | Response |
| --- | --- |
| No name, paddock, collar or location | That property is `null`; the rest is returned |
| Collar that has never reported | `batteryPercent` and `lastReceivedAt` are `null`. A battery level of `0` is a reading |
| No active alerts | `activeAlerts` is `[]` |
| Archived animal | `200` with `archivedAt` set. It stays viewable (AC-020.3) although the list leaves it out |
| Unknown key, zero, negative or not a number | `404` Problem Details with a `traceId` |
| Unexpected failure | `500` Problem Details without internal detail |

### Rules

- **Current assignments only** (BR-003, BR-005). Ended assignments are never shown as current.
- **Collar status** is the list's rule (BR-007, A7, Q17).
- **Location ownership** (BR-004). The position is the newest reading by GPS time among those attributed to this animal when they were stored, from any collar it has worn; ties go to the later receipt, then the later row. The collar's own last position is never used, because it may be a previous wearer's.
- **Stale** (BR-013, Q13). `isStale` is `false` only if the collar worn now recorded the reading during the current assignment, that collar is online and the animal's stored stale mark is not set. No freshness limit is applied while Q3 is open.
- **Alerts** are unresolved alerts about the animal, newest first, acknowledged or not (BR-014). Battery and offline alerts belong to collars and are not listed.
- **Time** is UTC; `timeZone` is the farm's, for display (BR-012).

The handler reads the clock once and makes its queries in one deferred transaction. They use the existing indexes; there is no migration.

The future map (PT-014) is designed around the position stored on the animal, which a late upload from an earlier collar does not move. In that case this view can show a newer, stale reading than the map.

### In the application

The animal ID in the list links to `/livestock/{id}`. The list's query stays in the address, for example `/livestock/7?type=Cattle&page=2`, and the back link rebuilds `/livestock` from the parts the list understands, so it survives a refresh, falls back to the plain list and cannot lead elsewhere. Times are shown in the farm's timezone with its abbreviation. An unreachable server (no answer, or `502` to `504`) and a server error have different messages, both with a retry.

### Measurements

One run on the developer's Mac, Release build, seeded database, 50 sequential requests per case straight to the API: medians 1.3 to 1.6 ms, slowest single request 200 ms (the first after start-up). Not a benchmark.

Tests: `LivestockDetailTests.cs`, `livestock-detail-page.spec.ts`, `farm-time.spec.ts`. Run them with the [usual commands](code-quality.md#commands).
