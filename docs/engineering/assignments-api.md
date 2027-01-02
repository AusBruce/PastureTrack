# Collar assignment and history

Assigning, replacing and removing collars (PT-033, FR-022, BR-003, BR-004, BR-012) and reading their history (PT-034, FR-023).

## Availability

[History](#history) can always be read. The writes are allowed as the other writes are: only in `Development` with `ReadOnly:Enabled` set to `false` (see [livestock](livestock-api.md#availability)). Otherwise they do not exist: `POST /api/v1/device-assignments` answers `405`, because the history shares its path, and `POST /{id}/end` answers `404`. `GET /api/v1/capabilities` reports `assignmentWrites`.

## Contract

`POST /api/v1/device-assignments` puts a collar on an animal.

```json
{ "livestockId": 7, "deviceId": 491, "replaceExisting": false }
{ "livestockId": 7, "deviceId": 492, "replaceExisting": true, "expectedAssignmentId": 563 }
```

`expectedAssignmentId` is the assignment the user was shown. It is required with a replacement and refused without one. The answer is `201`, with no `Location` because an assignment cannot yet be read on its own:

```json
{
  "id": 580,
  "livestockId": 7,
  "deviceId": 492,
  "startedAt": "2027-01-01T02:00:00Z",
  "endedAt": null,
  "replaced": { "id": 563, "deviceId": 491, "endedAt": "2027-01-01T02:00:00Z" }
}
```

`replaced` is `null` for a plain assignment.

`POST /api/v1/device-assignments/{id}/end` takes a collar off. It needs the body `{}` with `Content-Type: application/json`, so that another web page cannot send it without a preflight request. It answers `200` with the same shape and `endedAt` set.

| Status | When | Problem `type` (after `urn:pasturetrack:problem:`) |
| --- | --- | --- |
| `400` | A field is missing or wrong, with `errors` per field. A body that cannot be read has no `errors` | default |
| `415` | The body is not declared as JSON | default |
| `404` | Unknown animal, collar or assignment | `livestock-not-found`, `device-not-found`, `assignment-not-found` |
| `409` | The animal is archived | `livestock-archived` |
| `409` | The animal already has a collar | `animal-already-assigned` |
| `409` | The collar is already on an animal, named in `wearer` (`id`, `identifier`) | `device-already-assigned` |
| `409` | The animal's assignment is not the expected one | `assignment-changed` |
| `409` | The assignment has already ended | `assignment-ended` |
| `409` | The server's clock is not past the history it would follow | `assignment-time-conflict` |
| `503` | The database stayed locked through every attempt; `Retry-After: 1`. Nothing was written | `database-busy` |

## Rules

- **Times are the server's**, in UTC. Nothing can be backdated or scheduled.
- **Periods are half-open.** A replacement ends one assignment and starts the next at the same instant, which belongs to the new one.
- **History is kept.** A row is ended once and never deleted, reopened or moved.
- **Moving a collar** takes two steps: remove it, then assign it. No request takes a collar off another animal.
- **One transaction.** Every check is made inside the write lock before anything is written. A replacement saves the end of the old row first and then the new row, in the same `BEGIN IMMEDIATE` transaction, so a failure leaves the old assignment active.
- **Clock guard.** An assignment must end after it starts, and may not start before an earlier one of the same collar or animal ended. The database prevents two active rows, not overlapping ended ones.
- `LiveRevision` rises once per successful command and is stamped on the animal. `Livestock.Version` and `Devices.Version` do not move, so an open edit form is not disturbed.

## Location, telemetry and alerts

- Telemetry is not written. A reading belongs to whoever wore the collar when it was recorded (BR-004); [ingestion](telemetry.md#ingestion) does this and is tested against it (AC-022.5).
- The animal's stored position, if any, is marked stale (Q13). The collar's own position is never copied to an animal.
- No alert is raised, resolved or moved. An active breach alert stays until there is evidence of recovery (a working decision; see [alerts](alerts.md#boundary-breaches)).
- A collar that has never reported restarts its first-signal wait (A7) when assigned again.

## History

`GET /api/v1/device-assignments?livestockId={id}` lists the collars an animal has worn; `?deviceId={id}` lists the animals that have worn a collar. Send exactly one. `page` (1 to 1,000,000, default 1) and `pageSize` (1 to 100, default 25) are optional.

```json
{
  "subject": { "id": 7, "identifier": "LV-0007", "name": null, "archivedAt": null },
  "timeZone": "Australia/Melbourne",
  "items": [
    {
      "id": 580,
      "livestockId": 7,
      "livestockIdentifier": "LV-0007",
      "livestockName": null,
      "deviceId": 492,
      "deviceIdentifier": "COL-1492",
      "deviceLabel": "Red strap",
      "startedAt": "2027-01-01T02:00:00Z",
      "endedAt": null
    }
  ],
  "page": 1,
  "pageSize": 25,
  "totalCount": 1
}
```

`subject` is the animal or collar asked about; `name` is the animal's name or the collar's label.

| Status | When | Problem `type` |
| --- | --- | --- |
| `400` | Neither or both keys, or a value out of range, with `errors` per field | default |
| `404` | Unknown animal or collar | `livestock-not-found`, `device-not-found` |

- **Newest first**, by start time and then by key, so pages are stable. A page past the end has no items and the same `totalCount`.
- **No history** is `200` with empty `items` (AC-023.5).
- **Archived animals** keep their history; `subject.archivedAt` is set.
- **Read only** (AC-023.4). No route edits or deletes an assignment.
- **Times** are UTC; `timeZone` is the farm's, for display (AC-023.3, BR-012).

One deferred transaction reads the subject, the count and the page. The page is a single query that joins both parties, over the indexes on `(LivestockId, StartedAt)` and `(DeviceId, StartedAt)`. No migration was needed.

## Reading for a change

| Read | Addition |
| --- | --- |
| `GET /api/v1/livestock/{id}` | `collar.assignmentId` and `collar.label` |
| `GET /api/v1/devices/{id}` | `assignmentId`, `null` when unassigned |
| `GET /api/v1/devices` | `search` (ID or label) and `assignment=Unassigned` or `Assigned` |

## In the application

| Route | Reached from |
| --- | --- |
| `/livestock/{id}/collar/assign` | An animal without a collar |
| `/livestock/{id}/collar/replace` | An animal with a collar |
| `/livestock/{id}/collar/remove` | An animal with a collar |
| `/devices/{id}/assign` | An unassigned collar |
| `/devices/{id}/unassign` | An assigned collar |
| `/livestock/{id}/history` | Every animal, archived ones included |
| `/devices/{id}/history` | Every collar |

The history pages show ten entries at a time, as a table from 768 px and as cards below it. Each entry links to the other party and says whether it is current. Times are on the farm's clock with its abbreviation, which tells the repeated hour at the end of daylight saving apart. The page is kept in the address as `historyPage`, beside the list's own query.

Collars and animals are found by a server-side search, ten to a page. Nothing is sent until the user has reviewed the animal and the collars by name, and what is sent is what was reviewed. A write is never repeated automatically. After any failure the records are read again and a new review is needed; after an unanswered write the page says that it may have been saved.

## Limitations

- Attribution of new readings is covered by [ingestion](telemetry.md#ingestion).
- [Archiving an animal](livestock-api.md#archiving) also ends its assignment.
- There are no idempotency keys: sending a saved command again is refused by the rules above.

## Tests

- `PastureTrack.Domain.Tests`: attribution across a gap and a changeover, and the stale mark.
- `PastureTrack.Api.Tests/AssignmentCommandTests.cs`: contracts, refusals, simultaneous commands, rollback, the clock guard, read-only mode and the new reads.
- `PastureTrack.Api.Tests/AssignmentHistoryTests.cs`: history contracts, order, paging, refusals and read-only mode.
- `frontend/src/app/features/{livestock,devices}/*.spec.ts` and `shared/assignment-failure.spec.ts`: selection, review, failures, recovery, history and focus.
