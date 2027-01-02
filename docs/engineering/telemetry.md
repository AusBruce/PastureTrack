# Telemetry simulator and ingestion

Implemented by PT-016 (FR-010, and AC-022.5 of FR-022). All telemetry is simulated. **There is no HTTP endpoint that accepts telemetry**: the simulator calls the ingestion service in process.

## Ingestion

`TelemetryIngestion.IngestAsync` takes a batch of at most 1,000 readings, each a device identifier, latitude, longitude, battery percentage and UTC `RecordedAt`. The server sets `ReceivedAt`. One batch is one write transaction through `SqliteTransactionRunner` (`BEGIN IMMEDIATE`), so nothing it reads can change before it commits.

1. **Check** each reading. A refused reading is logged as a warning with its reason and does not affect the others.
2. **Find the collar** by identifier, ignoring case and outer spaces. An unknown identifier is refused; no collar is created (BR-002).
3. **Remove duplicates** of (`DeviceId`, `RecordedAt`), within the batch and against stored rows. The first wins. An identical repeat is counted and ignored; one with a different payload is logged. Neither counts as a receipt.
4. **Attribute** each reading to whoever wore the collar at `RecordedAt`, using half-open assignment periods (BR-004). The attribution is stored with the reading and never rewritten. The simulator also says whom it worked a position out for (`MadeFor`); if someone else wore the collar then, because it changed hands while the reading was being made, the reading is discarded. The next report replaces it.
5. **Apply**, in recorded order. The collar's `LastReceivedAt` always advances; its battery and position only for a newer recording. An animal moves only for the assignment that is **still open**, only forward in time, and never when archived.
6. **Stamp** `LiveRevision` once for a batch that stored anything, and commit. A batch that stores nothing writes nothing.

| Refused as | When |
| --- | --- |
| `InvalidIdentifier` | Missing, blank or longer than 50 characters |
| `UnknownDevice` | No such collar |
| `InvalidPosition` | Outside ±90 latitude or ±180 longitude, or not a number |
| `InvalidBattery` | Outside 0 to 100, or not a number |
| `InvalidTime` | Not UTC, or not set |
| `WearerChanged` | A simulated position made for one animal, for a time when the collar was not on it |
| `FutureTime` | More than `Monitoring:FutureToleranceSeconds` (60, proposed) ahead of the server. BR-008 asks for a small tolerance without giving its value |

Old readings are accepted however late. The stale mark on an animal clears only when the position that moved it is also current (see [freshness](map-api.md#freshness)), so a late upload moves the marker and leaves it stale.

### Concurrency and failure

- A label edit, an assignment change or an archive either commits before the batch reads or waits until it has committed. Ingestion never moves `Version`, so it causes no edit conflict.
- Because the write lock is held from the first read, the constraint violation retry described in the architecture is not needed and was not written.
- If the database stays busy, or anything fails, the whole batch rolls back, including the revision. The simulator logs it and does **not** resend: the next report supersedes it.
- A reading stamped ahead of the server, within the tolerance, is attributed with the assignments known when it arrives.
- Logs name the collar, time and reason, never coordinates.

Accepted readings also raise and resolve [alerts](alerts.md#when-conditions-are-judged) in the same transaction.

## Simulator

A `BackgroundService` on one application instance. It is **stopped when the application starts**, and its state is in memory only, so a restart forgets it.

| Endpoint | Effect |
| --- | --- |
| `GET /api/v1/simulator` | Running, interval and its limits, counts since the start, scenarios |
| `POST /api/v1/simulator/start` `{ "intervalSeconds": 30 }` | Reports at once, then on a `PeriodicTimer`. Repeating it adds no second loop; another interval replaces the timer |
| `POST /api/v1/simulator/stop` `{}` | Returns only after any cycle in progress has finished or been cancelled, so nothing is stored afterwards |
| `POST /api/v1/simulator/scenarios` `{ "deviceIdentifier": "COL-1001", "scenario": "Offline" }` | `Normal`, `BoundaryBreach`, `LowBattery` or `Offline`. All but `Offline` report once at once |

The `POST` routes exist only in `Development` with `ReadOnly:Enabled` set to `false` (ADR 0008); `GET /api/v1/capabilities` says so as `simulatorControl`. `404` is an unknown collar, `409` (`scenario-not-applicable`) a breach for a collar with no paddock to leave.

- The interval is 5 to 600 seconds, 30 by default (`Simulator:IntervalSeconds`, proposed, Q9).
- Cycles and scenario reports take turns, so they never overlap. A failed cycle is logged and the next one runs.
- `Simulator:Seed` makes the random choices repeatable.

**Which collars report.** Every collar on an animal, and every collar that has reported before. A spare that never has stays silent. Starting the simulator therefore also brings back the seeded offline collars, and their offline alerts resolve.

**Movement.** Steps of about 4 to 15 metres inside the animal's assigned paddock; an animal outside walks back; one without a paddock stays within the farm's paddocks. Battery falls slowly.

| Scenario | Behaviour |
| --- | --- |
| `BoundaryBreach` | Reports from beyond the paddock, which raises a breach alert |
| `LowBattery` | Reports 5 points below the farm's low battery threshold |
| `Offline` | Sends nothing. Shown as pending until more than 15 minutes after the last receipt, the usual rule (BR-007, Q18). No timestamp is altered |
| `Normal` | Ends the scenario. A battery that `LowBattery` ran down is recharged to about 95% (higher if the threshold requires it), even if other scenarios came in between. A collar that ran low by itself is left as it is |

A recharge stays owed until a recharged reading is stored, so a failed or cancelled report is made good by the next one. That memory, like the scenarios, is lost when the application restarts: a collar left low then stays low until it is given `LowBattery` and then `Normal`.

## Storage and performance

**By default nothing is deleted (Q6).** A disposable demonstration sets a [retention period](#retention). Measured: about 198 bytes a reading including indexes. With the 505 reporting collars of the demonstration farm at 30 seconds, the database grows by about **1.45 million rows, roughly 285 MB, a day**. Stop the simulator when it is not needed; to reclaim space, delete the database and seed again.

## Retention

Off unless `Telemetry:RetentionHours` is set, so a development database is never trimmed. The container image and the [Azure demonstration](azure-deployment.md) set 24.

| Setting | Default | Range |
| --- | --- | --- |
| `Telemetry:RetentionHours` | 0, keep everything | 0 to 8760 |
| `Telemetry:CleanupIntervalMinutes` | 10 | 1 to 1440 |
| `Telemetry:CleanupBatchSize` | 2000 | 1 to 10000 |

`TelemetryRetention` runs in process once at start and then on its interval. Each batch is one short write transaction, found through the (collar, recorded time) index, with a pause between batches so that other writers get in.

- A reading older than the period is removed, unless it is the newest its collar has, or the newest its animal has. A silent collar keeps its last one, and an animal keeps its last known position after its collar is removed (Q13).
- Only readings are removed. Who a reading belonged to (BR-004), assignments, alert episodes, current positions and the live revision are unchanged, so no client is told to read again.
- Movement history reaches back only as far as what is kept.
- A removed reading is no longer there to detect a duplicate by. Only the in-process simulator sends telemetry, and it never resends.
- The file does not shrink; freed pages are used again.

**Storage limit.** `Simulator:MaxStoredReadings` counts the readings held now. With retention off, reaching it stops the simulator. With retention on, the simulator stays running and skips reports until cleanup has made room.

Measured on an 8 GB, 8 core Mac, Release build, local SQLite holding 1.5 million readings (298 MB), with other programs running: one simulator cycle of 505 readings took 0.2 to 0.8 s over five runs.
