# Paddocks and paddock assignment

Creating, changing and retiring paddocks (PT-018, FR-008, BR-009, BR-011) and moving animals between them (PT-019, FR-009, BR-005, BR-012).

## Availability

Paddocks can always be read. Changes are allowed as other changes are: only in `Development` with `ReadOnly:Enabled` set to `false` (see [livestock](livestock-api.md#availability)). Otherwise the write routes do not exist: `POST`, `PUT` and `DELETE` on `/paddocks` answer `405`, and `/paddock-assignments` answers `404`. `GET /api/v1/capabilities` reports `paddockWrites`.

## Contract

All paths are under `/api/v1`.

| Request | Body | Answer |
| --- | --- | --- |
| `GET /paddocks` | | Active paddocks by name: `id`, `name`, `assignedAnimals` |
| `GET /paddocks/{id}` | | `id`, `name`, `boundary`, `version`, `assignedAnimals`, `retiredAt`. Retired paddocks can still be read |
| `POST /paddocks` | `name`, `boundary` | `201` with the paddock |
| `PUT /paddocks/{id}` | `name`, `boundary`, `version` | `200` with the paddock. Unchanged values do not move the version |
| `DELETE /paddocks/{id}?version=n` | | `204`. Retires; repeating it is also `204` |
| `POST /paddock-assignments` | `paddockId`, `animals: [{ livestockId, expectedAssignmentId }]` | `200` with `assigned` and `unchanged` (animal keys) |
| `POST /paddock-assignments/end` | `assignmentIds` | `200` with `ended` |
| `POST /paddock-assignments/{id}/end` | `{}` | `200` with the assignment |

`boundary` is `[{ "latitude": -36.70, "longitude": 144.20 }, …]`. The livestock list gives each animal's `paddockAssignmentId`, and its detail `paddock.assignmentId`: these are what a caller sends back as `expectedAssignmentId` (`null` for an animal with no paddock).

| Status | When | Problem `type` (after `urn:pasturetrack:problem:`) |
| --- | --- | --- |
| `400` | A field is missing or wrong, with `errors` per field (`name`, `boundary`, `boundary[2].latitude`). A body that cannot be read has no `errors` | default |
| `404` | Unknown paddock or assignment | `paddock-not-found`, `assignment-not-found` |
| `409` | Another paddock, retired ones included, has the name | `duplicate-name` |
| `409` | The paddock has changed since `version` | `version-conflict` |
| `409` | Animals are assigned; `assignedAnimals` says how many to move | `paddock-occupied` |
| `409` | The paddock has been retired | `paddock-retired` |
| `409` | Any entry of a bulk request cannot be applied. Nothing was changed; `animals` lists each with `reason`: `NotFound`, `Archived`, `Changed` or `Ended` | `paddock-assignments-refused` |
| `409` | A single assignment had already ended | `assignment-ended` |
| `409` | The server's clock is not past the history it would follow | `assignment-time-conflict` |
| `503` | The database stayed locked through every attempt; `Retry-After: 1`. Nothing was written | `database-busy` |

## Boundaries

A boundary is an open ring of WGS 84 points in drawing order, either way round. A last point that repeats the first is accepted and dropped. The server is authoritative; the browser applies the same rules in `features/paddocks/boundary.ts` and is tested with the same cases. Nothing is ever repaired or reordered.

Refused, each with its own message:

- a missing, non-numeric or out-of-range latitude (±90) or longitude (±180);
- fewer than three different points, or more than 200 (an assumed limit);
- a point given twice (closer than 1 × 10⁻⁹ degrees);
- points on one line, or an area under 1 × 10⁻¹² square degrees;
- a boundary that crosses or touches itself, with where it does so.

NetTopologySuite is used with x = longitude and y = latitude. The calculation is planar in degrees, so a paddock across the 180th meridian is not supported. A point on an edge counts as inside (BR-009); testing positions against boundaries is PT-020.

## Retirement

"Delete" retires (Q8, as proposed). A retired paddock leaves the lists, selectors, farm map and simulator, and cannot be edited or assigned to. Its row, its assignment history and all telemetry stay. There is no way to restore it.

A paddock with current assignments cannot be retired (BR-011). Current means an open assignment of an animal that is not archived, which is also what every paddock count shows. The check and the retirement are one write transaction.

Names are trimmed, and unique per farm ignoring the case of ASCII letters, including retired paddocks. Spaces inside a name are kept.

## Assignment

- **One time per request**, taken from the server in UTC. Each old assignment ends at the instant its new one starts; periods are half-open, and none has zero length.
- **All or nothing.** One unknown, archived or moved animal refuses the whole request.
- **Already there** means `unchanged`: nothing is written, whatever the caller expected, so sending a request again does no harm.
- **Stale requests** are refused: an animal not already there must still hold `expectedAssignmentId`.
- From 1 to 500 animals (an assumed limit), each named once.
- History is never rewritten or deleted. Moving an animal writes no reading, moves no marker and does not make its location stale.

## Concurrency

Every write holds SQLite's write lock from its first read to its commit, retrying only lock contention. The unique indexes (one open assignment per animal, one paddock per name) are the last safeguard.

| At the same time | Result |
| --- | --- |
| Two moves of one animal | One applies; the other is refused as `Changed` |
| Two edits of one paddock | One applies; the other gets `version-conflict` |
| Retiring and assigning | Either the paddock is `paddock-occupied` or the assignment is `paddock-retired` |
| Moving and unassigning | Exactly one applies |
| Archiving and assigning | No archived animal is left in a paddock |
| Telemetry and paddock changes | Both are stored; attribution is unaffected |

The browser never resends a write by itself. After a refusal or an unanswered request it reads the current state and asks the user to confirm again.

## Screens

| Route | Purpose |
| --- | --- |
| `/paddocks` | Active paddocks, on a map and as cards |
| `/paddocks/{id}` | Boundary, assigned count, retirement |
| `/paddocks/new`, `/paddocks/{id}/edit` | Name and boundary |
| `/paddocks/assign` | Assign, move and unassign animals |

The editor is the existing Leaflet component with a draft shape: click to add a corner and drag to move one. Every corner is also a pair of numbered fields, with buttons to add, insert, remove and clear, so no step needs the map. The form is the only copy of the boundary. No editing plug-in is used. Leaving with unsaved changes asks first.

On the assignment page, animals stay chosen across searches and pages and are all listed beside the results, and "select all" covers only the page shown. Archived animals are not listed. The selection holds what was shown when each animal was chosen, and only a read of that animal replaces it; a later page of the list never does, since it may be older, and the read of a preselected animal is cancelled once the user decides about it. An assignment sends every chosen animal, those shown as already there included, so the server checks them all.

## Other features

A committed change moves the farm's `LiveRevision` in the same transaction; a refused or rolled-back one does not. The simulator reads paddocks at each cycle: a moved animal walks to its new paddock in ordinary steps, and a retired paddock is no longer part of the farm. The map shows changes at its next refresh.

## For PT-020

AC-008.6 and AC-009.5 are not implemented: there is no breach evaluation yet. PT-020 must re-evaluate, in or after the same transaction:

| Change | Where | Animals |
| --- | --- | --- |
| Boundary changed | `PaddockWrites.ChangeAsync` | Those assigned to the paddock |
| Moved or unassigned | `PaddockAssignmentWrites.AssignAsync`, `EndAsync` | Those moved |
| Archived | Livestock archiving | Already resolves the animal's alerts |

`Paddock.Boundary` is the ring to test.

## Acceptance criteria

| Criterion | Where shown |
| --- | --- |
| AC-008.1 to AC-008.3 | `PaddockRuleTests`, `PaddockCommandTests`, `boundary.spec.ts`, `paddock-editor-pages.spec.ts` |
| AC-008.4, AC-008.5 | `PaddockCommandTests`, `paddock-editor-pages.spec.ts` |
| AC-008.6 | Deferred to PT-020 |
| AC-009.1 to AC-009.4 | `PaddockAssignmentTests`, `paddock-assign-page.spec.ts` |
| AC-009.5 | Deferred to PT-020 |

## Performance

Measured on an 8 GB, 8 core Mac, Release build, on the seeded farm (520 animals in the herd), other programs running. First is the first such request after the server started; the median is of 20 repeats (10 for 500 animals).

| Request | First | Median |
| --- | --- | --- |
| List paddocks | 118 ms | 1 ms |
| Paddock detail | 30 ms | 1 ms |
| Page of 25 animals to choose from | 44 ms | 2 ms |
| Create a paddock | 89 ms | 1 ms |
| Change a 200-point boundary | 11 ms | 2 ms |
| Move 1 animal | 52 ms | 2 ms |
| Move 25 animals | 7 ms | 6 ms |
| Move 500 animals | 78 ms | 113 ms |

Reads use one to three database commands whatever the herd size. A move uses six plus three for each animal (end, stamp and insert), which EF Core sends one at a time.

## Try it

Seed and start the API and the application (see the [README](../../README.md)), open **Paddocks**, choose **New paddock** and click the map or type the corners; then **Assign animals here**. To see a stale edit refused, open the same paddock's edit page in two windows and save both.
