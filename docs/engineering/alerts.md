# Alerts and thresholds

Implemented by PT-020 (FR-011, AC-008.6, AC-009.5), PT-021 (FR-012), PT-022 (FR-013) and PT-024 (FR-017). How open pages hear about a change is in [live updates](live-updates.md). All data is simulated.

## Alerts

| Type | Subject | Raised | Resolved |
| --- | --- | --- | --- |
| `BoundaryBreach` | Animal | A current position is outside the animal's paddock | A current position is inside or on the boundary; the animal no longer has a paddock; the animal is archived |
| `LowBattery` | Collar | The latest known battery is below the threshold | A later reading, or a changed threshold, puts it at or above |
| `Offline` | Collar | Silent for longer than the threshold | A reading is accepted, or a longer threshold no longer counts it silent |

An alert is one abnormal episode (BR-010). It has three independent times: `RaisedAt`, `AcknowledgedAt` and `ResolvedAt`. Status is derived, never stored (ADR 0007): `Resolved` if it has resolved, otherwise `Acknowledged` or `Open`. Both of the last two are **active**. Alerts are never deleted.

A subject has at most one active alert of a type, guarded by the partial unique indexes on (`Type`, `LivestockId`) and (`Type`, `DeviceId`). A condition that clears and returns opens a new alert. No schema change was needed for Sprint 6.

Where there is no usable evidence (no current position, no known battery) nothing is raised **and nothing is resolved**.

### When conditions are judged

| Change | Judged, in the same transaction |
| --- | --- |
| A reading is accepted | The collar's offline alert resolves; its battery, if the reading advanced the collar; the animal's breach, if the reading advanced the animal's position and is current |
| A paddock boundary is redrawn | Every animal assigned to it (AC-008.6) |
| Animals are assigned, moved or unassigned | Those animals (AC-009.5) |
| An animal is archived | Its alerts resolve |
| The thresholds are changed | Every collar |
| The monitor's timer | Every collar |

## Boundary breaches

A point on an edge or a corner is inside (BR-009), with a rounding tolerance of 1 × 10⁻⁹ degrees. It is not a GPS accuracy allowance: there is no consecutive-sample rule, delay or hysteresis (BR-008).

A position is evidence only if it says where the animal is now: recorded within `Monitoring:LocationFreshnessMinutes` (5), from the collar the animal is wearing, not older than the one held, and not marked stale. A delayed upload therefore neither raises nor resolves.

When a boundary or assignment changes, the stored position is judged only if it is still current. Otherwise an existing alert stays until there is evidence either way. No position is made up and no animal is moved. Removing or replacing a collar does not resolve a breach: the next current reading, from whichever collar the animal then wears, decides.

## Collars

- **Low battery:** below the farm's `LowBatteryPercent` (default 20). Exactly 20% is not low. An unknown level raises nothing (BR-006). A late reading older than the one held does not change the level. There is no recovery margin.
- **Offline:** silent for **more** than `OfflineMinutes` (default 15), measured from when the server received the last reading (BR-007). A collar never heard from is measured from its current assignment (A7); one that is also unassigned is awaiting its first signal and raises nothing (Q17). A collar that has reported is watched whether or not it is on an animal.

Both may be active for one collar. Going offline marks the animal's location stale (BR-013) and leaves any breach alert as it is.

### The monitor

Silence produces no event, so `AlertMonitor`, a `BackgroundService`, looks at every collar once when the application starts and then every `Monitoring:OfflineCheckSeconds` (30, 5 to 300). It runs in every mode, including read-only: it is in process and no request can steer it. One pass is one write transaction, so a reading cannot arrive between what it reads and what it writes. A failed pass is logged and the next one runs. It writes nothing when nothing changed.

An offline alert can therefore be up to one interval behind the collar status shown on a page, which is worked out when read.

**With the simulator stopped, no collar reports**, so after the offline threshold every collar that has reported is offline, correctly.

## API

| Request | Effect |
| --- | --- |
| `GET /api/v1/alerts?type=&status=&page=&pageSize=` | Newest first. `status` is `Open`, `Acknowledged`, `Resolved` or `Active`; `pageSize` at most 100, 25 by default. Returns `items` (`id`, `type`, `status`, the three times, `subject` with `kind`, `id`, `identifier`, `name`), `page`, `pageSize`, `totalCount`, `timeZone` |
| `POST /api/v1/alerts/{id}/acknowledge` `{}` | Returns the alert. Repeating it changes nothing and keeps the first time (AC-013.4). `404` `alert-not-found`; `409` `alert-resolved` if it resolved before anyone acknowledged it |
| `GET /api/v1/settings/thresholds` | `lowBatteryPercent`, `offlineMinutes`, `version` and the accepted ranges with their defaults |
| `PUT /api/v1/settings/thresholds` `{ "lowBatteryPercent", "offlineMinutes", "version" }` | Whole numbers, 1 to 99 and 1 to 1,440 (proposed). `400` with field errors; `409` `version-conflict` |

Saving thresholds judges every collar in the same transaction (AC-017.3), so stored alerts never disagree with stored settings. Stored readings are untouched. Saving the current values writes nothing.

The two writes exist only in `Development` with `ReadOnly:Enabled` set to `false` (ADR 0008). Elsewhere they are refused with `403`, and `GET /api/v1/capabilities` reports `alertWrites` and `settingsWrites` as `false`.

## Concurrency

Every evaluation and write holds SQLite's write lock from its first read to its commit and moves `LiveRevision` only if it changed something. Because active alerts are read under that lock, the "rerun once on a unique violation" step in the original design was not needed.

| At the same time | Result |
| --- | --- |
| Two deliveries of one condition | One alert |
| The monitor and a reading | One runs after the other, each seeing the other's result |
| Acknowledging and resolving | Either order leaves consistent times; a resolved alert gains no first acknowledgement |
| Two people saving thresholds | One applies; the other gets `version-conflict`, keeps their entries and chooses |
| Failure while recording an alert | The reading that caused it rolls back too |

## Screens

`/alerts` filters by type and status, keeping both and the page in the address, and states that acknowledging does not resolve. `/settings` holds the two thresholds; it keeps entries after a refusal and asks before leaving with unsaved ones. Dashboard alert counts link to the matching list.

## Seeded data

The seed's alerts are now judged like any other. On a freshly seeded database the first monitor pass raises offline alerts for `COL-1136` to `COL-1140`, which were last heard exactly one threshold before seeding. An older database raises one for every collar that has since been silent for too long. Nothing is reset.

## Demonstration

With the API and `npm start` running locally on a freshly seeded database, and two browser windows (one on `/alerts?status=Active`, one on `/map`):

1. Check the top bar says **Live**. Take an animal that has a paddock and a collar, for example one shown on the map.
2. Start the simulator on the map, then choose `BoundaryBreach` for its collar. A breach appears in both windows without a refresh.
3. Acknowledge it. It stays active.
4. Choose `Normal`. It resolves once a report is back inside, which can take several cycles.
5. Choose `LowBattery`, then `Normal`: a battery alert is raised and resolved.
6. Set **Offline after** to 1 minute on `/settings`, then choose `Offline`. The alert appears after a little over a minute.
7. Stop the API, watch the status change, start it again: the page reconnects and catches up.

Set `Monitoring__OfflineCheckSeconds=5` before starting the API to shorten the wait.

## Working decisions

For confirmation; none is an approved answer to its question.

| Question | Decision |
| --- | --- |
| Q2, GPS accuracy | No allowance beyond the rounding tolerance |
| Q4, recovery margin | None |
| Q16, unassigned collars | Watched once they have reported |
| Q19, acknowledging a resolved alert | Refused for a first acknowledgement |
| Collar removed during a breach | The alert stays until there is evidence of recovery |

## Limitations

- An animal moved to another paddock with no current position keeps an existing breach until it next reports.
- A collar removed during a breach leaves that alert active until the animal wears a reporting collar, is unassigned or is archived.
- There is no manual resolution (A4), no notification outside the application and no audit of who acknowledged, as there is no sign-in.
- The list has no index on the raised time. With 102,000 stored alerts the first page took 8 ms and page 4,000 took 105 ms.

## Acceptance criteria

| Criterion | Where shown |
| --- | --- |
| AC-008.6, AC-009.5 | `BreachAlertTests` |
| AC-011.1 to AC-011.6 | `AlertRuleTests`, `BreachAlertTests` |
| AC-012.1 to AC-012.4 | `DeviceAlertTests` |
| AC-013.1 to AC-013.5 | `AlertApiTests`, `alerts-page.spec.ts` |
| AC-017.1 to AC-017.3 | `AlertRuleTests`, `AlertApiTests`, `settings-page.spec.ts` |

## Performance

Measured on an 8 GB, 8 core Mac, Release build, on the seeded farm (532 animals, 510 collars), with other programs running. First is the first such call; median and p95 are of the repeats after it.

| Operation | First | Median | p95 |
| --- | --- | --- | --- |
| Ingest 490 readings, no condition changes | 448 ms | 169 ms | 227 ms |
| Ingest 490 readings, every battery alert raised or resolved | 124 ms | 101 ms | 118 ms |
| Ingest 490 readings, every animal crossing its boundary | 111 ms | 101 ms | 120 ms |
| Monitor pass, nothing to change | 4 ms | 3 ms | 6 ms |
| Alert list, 100 rows | 56 ms | 1 ms | 5 ms |
| Acknowledge | 16 ms | 1 ms | 2 ms |
| Save thresholds, every collar judged | 28 ms | 21 ms | 31 ms |
| Move 500 animals, each judged | 215 ms | 262 ms | 293 ms |
| Dashboard | 24 ms | 1 ms | 2 ms |

The ingestion rows are in process; the rest are over HTTP.
