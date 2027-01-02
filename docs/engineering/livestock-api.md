# Livestock

The list was introduced in PT-011 (FR-005, FR-006), the detail view in PT-012 (AC-005.2 to AC-005.4) registration and editing in PT-030 (FR-019) and archiving in PT-031 (FR-020).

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
      "activeAlertCount": 0,
      "paddockAssignmentId": 1
    }
  ],
  "page": 1,
  "pageSize": 25,
  "totalCount": 520
}
```

`totalCount` counts every match, not just the page. A page past the end has no items and the same `totalCount`.

`GET /api/v1/paddocks` returns the active paddocks ordered by name, each with `id`, `name` and `assignedAnimals`, for the paddock filter (see [paddocks](paddocks-api.md)).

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
  "version": 0,
  "timeZone": "Australia/Melbourne",
  "paddock": { "id": 4, "name": "North Ridge", "assignmentId": 1 },
  "collar": {
    "id": 1,
    "identifier": "COL-1001",
    "label": "Red strap",
    "assignmentId": 1,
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

- **Current assignments only** (BR-003, BR-005). Ended assignments are never shown as current. `collar.assignmentId` identifies the one shown, for [replacing or removing it](assignments-api.md).
- **Collar status** is the list's rule (BR-007, A7, Q17).
- **Location ownership** (BR-004). The position is the newest reading by GPS time among those attributed to this animal when they were stored, from any collar it has worn; ties go to the later receipt, then the later row. The collar's own last position is never used, because it may be a previous wearer's.
- **Stale** (BR-013, Q13). `isStale` is `false` only if the collar worn now recorded the reading during the current assignment, that collar is online and the animal's stored stale mark is not set. The reading must also be within the [freshness limit](map-api.md#freshness) (proposed, Q3).
- **Alerts** are unresolved alerts about the animal, newest first, acknowledged or not (BR-014). Battery and offline alerts belong to collars and are not listed.
- **Time** is UTC; `timeZone` is the farm's, for display (BR-012).

The handler reads the clock once and makes its queries in one deferred transaction. They use the existing indexes; there is no migration.

The [farm map](map-api.md) uses the position stored on the animal, which a late upload from an earlier collar does not move. In that case this view can show a newer, stale reading than the map.

### In the application

The animal ID in the list links to `/livestock/{id}`. The list's query stays in the address, for example `/livestock/7?type=Cattle&page=2`, and the back link rebuilds `/livestock` from the parts the list understands, so it survives a refresh, falls back to the plain list and cannot lead elsewhere. Times are shown in the farm's timezone with its abbreviation. An unreachable server (no answer, or `502` to `504`) and a server error have different messages, both with a retry.

### Measurements

One run on the developer's Mac, Release build, seeded database, 50 sequential requests per case straight to the API: medians 1.3 to 1.6 ms, slowest single request 200 ms (the first after start-up). Not a benchmark.

Tests: `LivestockDetailTests.cs`, `livestock-detail-page.spec.ts`, `farm-time.spec.ts`. Run them with the [usual commands](code-quality.md#commands).

## Registration and editing

### Availability

There is no sign-in, so the API is read-only unless configuration sets `ReadOnly:Enabled` to `false`, and that is honoured **only in `Development`** (ADR 0008). `appsettings.Development.json` sets it, so `dotnet run` accepts changes locally. A missing or unreadable value means read-only. Otherwise the `POST` and `PUT` routes do not exist and answer `405`, and the archive route answers `404`. `GET /api/v1/capabilities` returns `{ "livestockWrites": true, "deviceWrites": true, "assignmentWrites": true }`, or `false` for all; the application offers a change only after a `true`, whatever way the frontend was built. PT-035 replaces this with the fail-closed guard of DA-001.

### Contract

`POST /api/v1/livestock` registers an animal.

```json
{ "identifier": " LV-0600 ", "type": "Cattle", "name": "Clover" }
```

`201` with `Location: /api/v1/livestock/533`:

```json
{ "id": 533, "identifier": "LV-0600", "name": "Clover", "type": "Cattle", "version": 0 }
```

`PUT /api/v1/livestock/{id}` replaces the name and type. A missing or blank `name` clears it. `version` is the one last read.

```json
{ "type": "Sheep", "name": null, "version": 0 }
```

`200` with the same shape as above.

| Field | Rule |
| --- | --- |
| `identifier` | Registration only. Required, 1 to 50 characters without outer spaces, unique ignoring case, archived animals included (BR-001). Stored as typed, without outer spaces. Any value in a `PUT` is refused |
| `type` | Required: `Cattle` or `Sheep`, ignoring case |
| `name` | Optional, up to 100 characters without outer spaces |
| `version` | Update only. Required, the number last read |

| Status | When | Problem `type` |
| --- | --- | --- |
| `400` | A field is invalid, with `errors` per field. A body that cannot be read has no `errors` | default |
| `404` | Unknown animal | default |
| `409` | Identifier in use, with `errors.identifier` | `urn:pasturetrack:problem:duplicate-identifier` |
| `409` | `version` is not the current one | `urn:pasturetrack:problem:version-conflict` |
| `409` | The animal is archived | `urn:pasturetrack:problem:livestock-archived` |
| `409` | Registration before a farm exists | `urn:pasturetrack:problem:farm-missing` |
| `503` | The database stayed locked through every attempt; `Retry-After: 1`. Nothing was written | `urn:pasturetrack:problem:database-busy` |

Branch on `type`, not on titles.

### Uniqueness and concurrency

- Each write is one `BEGIN IMMEDIATE` transaction run by `SqliteTransactionRunner`; only lock contention is retried.
- **The unique index decides** whether an identifier is free. There is no check beforehand, so two simultaneous registrations give one `201` and one `409`.
- An update loads the animal inside the write lock and compares `version` **before anything else is decided**: a stale version is refused even when the values sent match the saved ones.
- `version` counts user edits. It moves only when the name or type differs, and telemetry never moves it, so a reading that arrives during an edit causes no conflict and is kept.
- A write changes one `Livestock` row. Assignments, telemetry, paddocks, collars, alerts and `LiveRevision` are untouched. No migration was needed.

### In the application

| Route | Page |
| --- | --- |
| `/livestock/new` | Register, reached from the list |
| `/livestock/{id}/edit` | Edit name and type, reached from the detail page |

The list query stays in the address through both. A successful save opens the animal's page, replacing the form in history, and says so once.

- The type selector is disabled, and the text fields are read-only, while a save is out.
- A write is never repeated automatically, and further submits are ignored while one is out. Entries are kept after every failure.
- **Unknown outcome.** With no answer, or a `500`, `502`, `504` or a `503` without the busy type, the write may have happened, and the page says so. Registering again then reports the identifier as in use and links to it in the list. Editing again reports a version conflict showing what was saved. There are no idempotency keys.
- **Version conflict.** The page reads and shows the saved name, type and version beside the user's entries. The user takes the saved values, or saves their own over them using the version shown. Another change in between is another conflict.
- There is no warning about leaving a form with unsaved changes, and no suggested identifier.

Tests: `LivestockCommandTests.cs`, `livestock-register-page.spec.ts`, `livestock-edit-page.spec.ts`, `save-failure.spec.ts`.

## Archiving

Retires an animal that has left the herd (PT-031, FR-020, AC-020.1 to AC-020.5). Writes are allowed as for [registration](#availability).

### Decision for review (Q10)

This implements the **proposed** answer to Q10: archiving ends the animal's current assignments and resolves its own alerts in one operation, rather than refusing until the assignments are removed. Restoring an animal is not offered (Q11). Nothing is deleted.

### Contract

`POST /api/v1/livestock/{id}/archive` with what the user was shown:

```json
{ "version": 3, "expectedAssignmentId": 31, "expectedPaddockId": 4 }
```

A missing or `null` expectation says that the animal had no collar, or no paddock, so leaving one out can never end it unseen. `200`:

```json
{ "id": 7, "archivedAt": "2027-01-01T02:00:00Z" }
```

| Status | When | Problem `type` (after `urn:pasturetrack:problem:`) |
| --- | --- | --- |
| `400` | `version` is missing or negative, or the body cannot be read | default |
| `415` | The body is not declared as JSON | default |
| `404` | Unknown animal | default |
| `409` | `version` is not the current one | `version-conflict` |
| `409` | The collar assignment or paddock is not the expected one | `assignment-changed` |
| `409` | The server's clock is not past the start of an assignment to end | `assignment-time-conflict` |
| `503` | The database stayed locked through every attempt; `Retry-After: 1`. Nothing was written | `database-busy` |

**Repeating it changes nothing.** An animal that is already archived answers `200` with the original `archivedAt`, whatever the request expects, so a lost answer is safe to resolve.

### What one archive does

All in one `BEGIN IMMEDIATE` transaction, at one server instant in UTC. A failure at any step leaves everything as it was.

| Record | Effect |
| --- | --- |
| Animal | `archivedAt` set once; a stored position is marked stale (BR-013); stamped with the new `LiveRevision` |
| Collar assignment | Ended. The collar is then unassigned and can be used again |
| Paddock assignment | Ended |
| Active alerts about the animal | Resolved, because it is no longer monitored. Acknowledgement is not changed (BR-014) |
| Low battery and offline alerts | Unchanged: they are about the collar |
| Telemetry, ended assignments, resolved alerts, identifier | Unchanged. The identifier stays reserved (BR-001) |

`Farm.LiveRevision` rises once. `Livestock.Version` does not move, because it counts edits by a user.

Afterwards the animal is left out of the list, the dashboard total and the collar picker's animals. Its detail page stays readable, and it cannot be edited or given a collar.

### In the application

**Archive animal** on the detail page opens a dialog that names the animal, its collar and its paddock and says what will happen. Cancel and Escape close it without sending anything, and focus returns to the button. While the request is out it cannot be dismissed or sent again. After any failure the record is read again and the dialog offers only Close, so another attempt needs a new review.

### Limitations

- **Past alerts** are kept but have no page yet, so that part of AC-020.3 waits for the alert views. [Movement history](map-api.md#get-apiv1livestockidmovements) is shown for archived animals (PT-017).
- The [map](map-api.md) leaves archived animals out (AC-020.2).
- **Paddock assignment** has no write yet. PT-019 must refuse an archived animal (AC-020.5).
- [Ingestion](telemetry.md#ingestion) gives a new reading no wearer once archiving has ended the assignment, and never moves an archived animal.

Tests: `ArchiveTests.cs`, `livestock-archive.spec.ts`.
