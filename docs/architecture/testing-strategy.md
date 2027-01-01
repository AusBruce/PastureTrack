# PastureTrack – Testing Strategy

Related: [Overview](architecture-overview.md) · [Frontend](frontend-architecture.md) · [Backend](backend-architecture.md) · [Business rules](../product/business-rules.md)

Planned approach. So far only the application shell and routing tests (PT-007), the API health and diagnostics tests (PT-004), the Domain dependency test (PT-005) the domain, persistence, concurrency and seed tests (PT-008) and the dashboard API and page tests, including BR-006 and BR-007 boundaries with a controlled clock (PT-009, PT-010), and the livestock list query, paging and address-state tests (PT-011) the livestock detail API, page and farm-time tests (PT-012) the device API and page tests (PT-013) and the livestock and device registration and update tests, including concurrent writes (PT-030, PT-032), and the collar assignment tests, including concurrent commands, rollback and read-only routes (PT-033), and the archiving and assignment history tests (PT-031, PT-034), and the map, paddock display, ingestion, simulator and movement history tests (PT-014 to PT-017), exist. Browser journeys are run by hand and are not in the repository or CI.

## Levels

Many domain tests, a solid layer of API tests against **real SQLite files**, focused frontend tests and a few end-to-end journeys. The EF Core in-memory provider is not used, because it ignores the constraints being relied on.

| Level | Tools | Covers |
| --- | --- | --- |
| Domain | xUnit, fake `TimeProvider` | Policies and boundary values |
| API and persistence | `WebApplicationFactory`, temporary SQLite file | Endpoints, handlers, constraints, concurrency, read-only guard, logging |
| SignalR | .NET client against the test server | Event after commit; no publication after rollback; no client-callable methods |
| Frontend | Vitest, Angular `TestBed`, `HttpTestingController` | Components, services, signals, streams with fake timers, form validation, HTTP clients, UI states, reconnection reload |
| End to end | Playwright, axe | Critical journeys, 360, 768 and 1280 px layouts, accessibility; map tiles stubbed |

Automated accessibility scans are supplemented by manual keyboard and screen reader checks.

## Representative scenarios

| Scenario | Expected | Level |
| --- | --- | --- |
| Battery at 20% and at 19.9% | No alert; one alert | Domain |
| Silence of 15:00 and 15:01 | Online; offline | Domain, plus monitor with fake clock |
| Point on an edge, on a vertex and just outside | Inside; inside; breach | Domain |
| Second collar on an animal; one collar on two animals | `409` | API |
| Parallel assignment attempts | Exactly one succeeds; one active row | API |
| Ten outside readings; parallel evaluation | One active alert | Domain; API |
| Acknowledge while still breaching | Acknowledged and still active | Domain, API |
| Late reading after a collar moves | Attributed to the earlier animal | Domain, API |
| Telemetry arriving during a user edit | No false conflict | API |
| Sydney daylight saving overlap | Two instants shown distinctly | Frontend |

## Concurrency and contention

API tests against a file database, with a second connection used to hold the write lock.

| Scenario | Expected |
| --- | --- |
| Lock released within the retry budget | Command succeeds once; no duplicate rows |
| Lock held beyond the budget | `503` with `Retry-After`; nothing written or published |
| Stale `Version` | `409` version conflict; no automatic retry |
| Rule or unique constraint violation | `409` rule conflict; no contention retry |
| Telemetry batch fails part way | Telemetry, state, alerts and revision all roll back |
| Batch contains an already stored reading | Duplicate skipped; other readings saved |
| Read during an open write transaction | Read succeeds with the last committed data |
| Dashboard read while ingesting | Consistent counts; does not take the write lock |
| Assignment change during ingestion | Each reading attributed consistently; one active assignment |

## Live state and recovery

| Scenario | Expected | Level |
| --- | --- | --- |
| Publication fails after commit, client stays connected | Next reconciliation shows the change | API and frontend |
| First connection attempt fails | Data still loads; retries; indicator shown | Frontend |
| Reconnection | Snapshot reloaded | Frontend |
| Event older than the snapshot, or repeated | Ignored | Frontend |
| Notice received during a reload | One further reload | Frontend |
| Changed `dataSetId` | Held state discarded | Frontend |
| Delayed reading after collar replacement or removal | In the earlier period's history; current position unchanged | API |
| Reading exactly at an assignment changeover | Attributed to the new assignment | Domain |
| Two readings with equal device and time | First kept | API |
| Device goes offline, then uploads only old readings | Online, location still stale | Domain, API |
| Assignment change, stale transition or archive | `LiveRevision` increases | API |
| Any of those, or ingestion, rolls back or is retried | State and `LiveRevision` change together exactly once, or not at all | API |

The "current location" cases assert the proposed Q3 limit, and change with it.

## Read-only mode (DA-001)

| Scenario | Expected |
| --- | --- |
| Every registered non-`GET` endpoint, found by enumeration | `403`, data unchanged |
| Unsafe method to an unknown path, or to a path resembling the hub | `403` |
| Exempt hub requests | Connection works over each transport |
| Hub type inspection and attempted invocation | No client-callable method |
| Every `GET` endpoint | Database unchanged |
| Mode setting missing or unreadable | Read-only |
| Writable setting outside `Development` | Application does not start |
| Simulator running in read-only mode | Telemetry and alerts continue |

## Rule mapping

| Rules | Primary level |
| --- | --- |
| BR-001, BR-002, BR-003, BR-004, BR-005, BR-010, BR-011 | API with SQLite, plus Domain |
| BR-006, BR-007, BR-008, BR-009, BR-013, BR-014 | Domain, plus API |
| BR-012 | API and frontend |

Tests carry rule IDs so that the NFR-007 mapping stays traceable; see [testing conventions](../engineering/code-quality.md#business-rule-traceability).

## When tests run

| Stage | Runs |
| --- | --- |
| Local | Tests relevant to the change, then the full suite before a Pull Request |
| CI (since PT-006) | Build, lint, frontend, domain and API tests, and a secret scan, on every Pull Request and push to `main`. A test project that discovers no tests fails the run |
| CI (from PT-025) | Adds Playwright |
| Local only | NFR-001 timing, measured in the environment defined by the requirement |
