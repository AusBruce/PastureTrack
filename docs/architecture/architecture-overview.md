# PastureTrack – Architecture Overview

| Item | Value |
| --- | --- |
| Issue | PT-001 |
| Status | Accepted after architecture review (PT-001) |
| Related | [Frontend](frontend-architecture.md) · [Backend](backend-architecture.md) · [Testing](testing-strategy.md) · [Requirements](../product/product-requirements.md) |

This describes a **planned** design. The application shell, API skeleton, database with simulated data and dashboard counts exist (PT-004, PT-007, PT-008, PT-009, PT-010), as do the livestock list and detail views (PT-011, PT-012) and the collar device list and detail views (PT-013); other business features are not implemented and performance has not been measured.

## Summary

- A **modular monolith**: one Angular single-page application and one ASP.NET Core process that hosts the API, SignalR hub, telemetry simulator and offline monitor, with one SQLite database.
- Business rules live in a dependency-light **Domain** project. The API is organised as vertical slices.
- Alerts are evaluated on the server, in the same transaction as the telemetry.
- SignalR delivers changes; the REST API remains the source of truth, and clients reconcile against it to recover missed notifications.
- A fail-closed guard enforces the read-only public demonstration.

There are no microservices, message brokers, caches or state management libraries. Add them only when a requirement or measurement calls for one.

## Technology stack

Versions were checked on 29 December 2026 against the npm registry, NuGet, the .NET release index and Angular's 22.3.x documentation source. Compatibility rests on **declared version ranges**; the combination has not been installed or built. PT-003 and PT-004 confirm it by building.

| Technology | Pin | Constraint |
| --- | --- | --- |
| Node.js | 24 LTS, 24.15 or later | Angular 22 supports `^22.22.3`, `^24.15.0` or `>=26.0.0` |
| Angular, Angular CLI, Angular Material | 22.3.x | Current active major |
| TypeScript | **6.0.x** | Angular 22 requires `>=6.0 <6.1`; the npm `latest` tag (7.x) is incompatible |
| RxJS | 7.8.x | Within Angular's supported range |
| Vitest | 5.x | Accepted by `@angular/build` |
| angular-eslint, typescript-eslint | 22.x, 8.x | typescript-eslint supports TypeScript below 6.1 |
| Leaflet | **1.9.4** | 2.0 is still beta; the intended polygon editor requires 1.x |
| Playwright, axe | 1.66.x, 4.14.x | |
| .NET, ASP.NET Core | 10 LTS | Supported to 14 November 2028 |
| EF Core SQLite, MVC Testing | **10.0.x** | NuGet's latest is 11.x; do not use |
| `@microsoft/signalr` | **10.0.x** | Match the server major; npm `latest` is 11.x |
| NetTopologySuite | 2.6.x | In memory only; no SpatiaLite |
| xUnit | v3 | Runner support confirmed in PT-004 |

PT-003 and PT-004 must pin these versions and commit lock files and `global.json`.

## System context

```mermaid
flowchart LR
  M[Farm Manager] --> PT
  O[Farm Operator] --> PT
  V[Public visitor<br/>read-only] --> PT
  PT[PastureTrack<br/>simulated data] --> T[Map tile provider]
```

## Containers

```mermaid
flowchart TB
  B[Angular SPA] -->|REST /api/v1| API
  B <-->|SignalR /hubs/monitoring| HUB
  B -->|tiles| T[Tile provider]
  subgraph P[ASP.NET Core process]
    API[Feature endpoints]
    HUB[Monitoring hub]
    SIM[Telemetry simulator]
    OFF[Offline monitor]
    DOM[Domain rules]
  end
  API --> DB[(SQLite)]
  SIM --> DB
  OFF --> DB
```

## Component interactions

```mermaid
flowchart LR
  SIM[Simulator] --> ING[Telemetry ingestion]
  ING --> RULES[Domain policies<br/>battery, offline, geofence]
  OFF[Offline monitor] --> RULES
  CMD[Paddock and assignment commands] --> RULES
  RULES --> ALERT[Alert service<br/>raise or resolve]
  ALERT --> DB[(SQLite)]
  ING --> DB
  ALERT -->|after commit| PUB[Monitoring publisher]
  PUB --> HUB[SignalR hub]
```

## Telemetry, end to end

```mermaid
sequenceDiagram
  participant S as Simulator
  participant I as Ingestion
  participant D as Domain rules
  participant DB as SQLite
  participant H as SignalR hub
  participant W as Angular
  S->>I: Batch of readings
  I->>I: Validate, reject and log bad readings
  I->>DB: Begin transaction, load devices and assignments
  I->>D: Evaluate newer readings
  D-->>I: Raise or resolve decisions
  I->>DB: Save telemetry, latest state and alerts, then commit
  I-->>H: Publish changes after commit
  H-->>W: positionsChanged, alertsChanged
  W->>W: Update signals, then changed markers only
```

| Mode | Operations |
| --- | --- |
| Synchronous, within one transaction | Validation, attribution, persistence, rule evaluation, alert changes, user commands |
| Asynchronous | Telemetry generation, offline checks, SignalR publishing, interface rendering |

A failed publish is logged and never rolls back data; clients recover by [reconciling over REST](backend-architecture.md#reliability-and-reconciliation), even if they stayed connected. Database calls run synchronously in the SQLite provider despite their async signatures. A queue between the simulator and ingestion is deferred: there is one producer, and awaiting it gives natural back-pressure.

## Repository structure

```text
PastureTrack/
├── README.md, CLAUDE.md
├── AGENTS.md                  # PT-002
├── docs/{product,planning,architecture}/
├── frontend/                  # PT-003
│   ├── src/app/
│   └── e2e/                   # PT-025
├── backend/                   # PT-004
│   ├── src/PastureTrack.Domain/
│   ├── src/PastureTrack.Api/
│   └── tests/{PastureTrack.Domain.Tests,PastureTrack.Api.Tests}/
└── .github/                   # templates (PT-002), workflow (PT-006)
```

Folders are created when a ticket first needs them.

## Security and public access

### Read-only enforcement (DA-001)

One guard at the start of the API pipeline, before routing.

**Fail closed**

1. In read-only mode, every method except `GET`, `HEAD` and `OPTIONS` returns `403` as Problem Details, so new endpoints and unknown paths are refused by default.
2. Read-only applies unless configuration explicitly disables it (AC-DA1.5). A missing or unreadable value means read-only.
3. Disabling it is accepted **only in the `Development` environment**. Elsewhere the application refuses to start, so one stray setting cannot make a public deployment writable. An unset environment name defaults to `Production`. This is the accepted policy for the initial release; authenticated write access in production needs a separate, approved architecture decision.
4. PT-027 must never run a public deployment as `Development`, and verifies after each deployment that a write is refused.

**Narrow SignalR exemption**

5. Only these exact method and path pairs are exempt, needed for negotiation and the fallback transports; no prefix matching:

| Method | Path |
| --- | --- |
| `POST` | `/hubs/monitoring/negotiate` |
| `POST` | `/hubs/monitoring` |
| `DELETE` | `/hubs/monitoring` |

6. The hub declares no client-callable methods, including streaming ones, and its connection lifecycle methods change no data. Client messages sent through the exempt paths therefore have nothing to invoke.

**Other rules**

7. `GET` endpoints never change data, and HTTP method override is not enabled.
8. The simulator and offline monitor run in-process and continue (AC-DA1.4). In public mode the simulator is to start from configuration (PT-035; today it only starts on command); its control endpoints are refused.
9. The interface reads the mode from `GET /api/v1/config`, hides change actions and shows a banner. This is presentation, not protection.
10. Backend tests [cover every external write surface](testing-strategy.md#read-only-mode-da-001).

The guard is delivered in PT-035; rules 6 and 7 apply from PT-004 onwards. No authentication or middleware exists yet. Until then, the livestock (including archive), device and assignment write routes are registered only in `Development` with `ReadOnly:Enabled` set to `false`, and `GET /api/v1/capabilities` tells the interface whether they are ([PT-030](../engineering/livestock-api.md#registration-and-editing), [PT-032](../engineering/devices-api.md#registration-and-editing), [PT-033](../engineering/assignments-api.md), [PT-031](../engineering/livestock-api.md#archiving)); rule 9 may extend or replace it. See [ADR 0008](decisions/0008-read-only-demonstration.md).

### Other controls

| Topic | Decision |
| --- | --- |
| CORS | Not enabled: one origin when deployed, Angular proxy in development |
| Configuration | `appsettings` for non-secrets; user secrets or environment variables otherwise. No secrets are currently needed |
| Input | Validated on client and server (NFR-008) |
| Errors | No stack traces or internals outside development |
| Abuse | Page size caps; rate limiting considered in PT-027 |
| Authentication and roles (FR-018) | Deferred. Route groups are where policies would attach; no identity tables or placeholder users |
| Demonstration hosting | Deferred to PT-027. Intended: one instance, database on local disk, reseeded at start. SQLite on App Service's network storage is reported to be unreliable; verify before choosing |

## Delivery and AI-assisted workflow

Git rules are in [CLAUDE.md](../../CLAUDE.md); the sequence is in the [roadmap](../planning/sprint-roadmap.md#delivery-workflow).

```mermaid
flowchart LR
  I[Issue] --> B[Branch]
  B --> C[Claude Code<br/>scoped work]
  C --> L[Local checks]
  L --> PR[Pull Request]
  PR --> CI[GitHub Actions<br/>from PT-006]
  PR --> X[Codex review<br/>from PT-002]
  CI --> H{Human review}
  X --> H
  H -->|approve| M[Merge]
```

| Concern | Responsibility |
| --- | --- |
| Local | Fast feedback before pushing |
| CI | Build, lint and test as a required check. Never deploys |
| Codex review | Independent and advisory; findings are assessed, and it never approves or merges |
| Human | Sole authority to merge |
| Deployment | Separate workflow, explicitly triggered (PT-027) |

`AGENTS.md` (PT-002) should stay short: links to requirements, rules and architecture, and two or three rules under `## Code Review Rules`. Formatting and linting stay in CI. PT-002 confirms the current Codex setup.

## Requirement traceability

| Requirements | Components |
| --- | --- |
| FR-001, FR-002 | Dashboard slice and feature; latest device state |
| FR-003, FR-004, FR-015 | Map feature; position and movement queries |
| FR-005, FR-006, FR-019, FR-020 | Livestock slice and feature |
| FR-007, FR-021, FR-022, FR-023 | Devices slice and feature; device assignments |
| FR-008, FR-009 | Paddocks slice; boundary editor; geofence validation |
| FR-010 | Simulator; ingestion |
| FR-011, FR-012, FR-013, FR-017 | Domain policies; alert service; offline monitor; farm thresholds |
| FR-014 | Hub; publisher; live connection |
| FR-016 | Deferred; list queries are the extension point |
| FR-018 | Deferred; route groups are the extension point |
| BR-001, BR-002, BR-003, BR-004, BR-005, BR-006, BR-007, BR-008, BR-009, BR-010, BR-011, BR-012, BR-013, BR-014 | [Rule enforcement](backend-architecture.md#business-rule-enforcement) |
| NFR-001, NFR-005 | Lazy routes; single dashboard query; server paging; latest state |
| NFR-002, NFR-004, NFR-006 | Angular Material; shared state panel; non-map alternatives |
| NFR-003 | Domain project; feature import rule |
| NFR-007, NFR-010 | [Testing strategy](testing-strategy.md); CI |
| NFR-008, NFR-009 | Validation; configuration; Problem Details; structured logs |
| DA-001 | Read-only guard |

## PT-001 acceptance criteria

| Criterion | Where met |
| --- | --- |
| Decisions on frontend structure, state, API style, persistence, real-time transport and mapping, with reasons | [Frontend](frontend-architecture.md), [Backend](backend-architecture.md), [ADRs](#architecture-decision-records) |
| Supported tool and framework versions confirmed | [Technology stack](#technology-stack) |
| Geofence calculation and time handling stated | [Map and geofencing](backend-architecture.md#map-and-geofencing), [Data conventions](backend-architecture.md#keys-time-and-transactions) |
| Backend read-only enforcement stated | [Read-only enforcement](#read-only-enforcement-da-001) |
| No application code produced | Documentation only |

## Risks

| Risk | Mitigation | When |
| --- | --- | --- |
| SQLite write contention and blocked threads | Short transactions, bounded busy timeout and whole-transaction retries, concurrency tests | PT-008, PT-016 |
| Telemetry growth | Decide Q6 and Q9; disposable demonstration database | Before PT-016 |
| Map rendering performance | Update changed markers only; measure with 500; cluster only if needed | PT-014, PT-026 |
| Missed or unpublished events | Reconnection with backoff and periodic REST reconciliation | PT-023 |
| Duplicate or concurrent processing | Unique indexes and transactions | PT-016, PT-020 |
| Geospatial accuracy and flapping | Rounding tolerance only; Q2 stays open | PT-020 |
| Data consistency | Alerts committed with telemetry; publish afterwards | PT-016, PT-020 |
| Late readings restoring old positions | Active-assignment check and `LiveRevision` ordering | PT-016, PT-023 |
| Public deployment becomes writable | Fail-closed guard, `Development`-only override, write surface tests, post-deployment check | PT-035, PT-027 |
| Second instance duplicates the simulator | Single instance only; document and enforce | PT-027 |
| Incompatible "latest" packages | Pin majors; commit lock files | PT-003, PT-004 |
| Excessive complexity | Add a pattern only when a concrete need appears | Every ticket |

Sprint 2 seeds telemetry relative to seeding time, but the simulator arrives in Sprint 4, so every collar will correctly appear offline 15 minutes after seeding. PT-008 should include a simple reseed command.

## Deferred to implementation tickets

| Detail | Ticket |
| --- | --- |
| Lint, dependency check and secret scanning tools | Chosen in PT-005: [code quality](../engineering/code-quality.md) |
| Exact request and response contracts | Each feature ticket |
| Simulator movement model and clock tolerance | PT-016 |
| Polygon editor, its licence and accessibility | PT-018 |
| Event payload details | PT-023 |
| Hosting | PT-027 |

## Open product questions affecting design

Q3 (what "current" means) must be decided before PT-020 can be completed and affects PT-014. Q6 and Q9 shape PT-016. Q8 affects paddock name reuse. Q10 affects Sprint 3. Q15 to Q19 were raised by PT-001. See [open questions](../product/product-requirements.md#11-open-questions); none is decided here.

## Architecture decision records

| ADR | Decision |
| --- | --- |
| [0001](decisions/0001-modular-monolith.md) | Modular monolith with vertical slices and a Domain project |
| [0002](decisions/0002-angular-structure.md) | Feature-based Angular 22, zoneless |
| [0003](decisions/0003-signals-rxjs-state.md) | Signals for state, RxJS for events over time, no NgRx |
| [0004](decisions/0004-sqlite-efcore-time.md) | SQLite with EF Core; UTC timestamps |
| [0005](decisions/0005-realtime-signalr.md) | SignalR, with REST as the source of truth |
| [0006](decisions/0006-mapping-geofencing.md) | Leaflet; server-side geofencing |
| [0007](decisions/0007-alert-lifecycle.md) | Independent acknowledgement and resolution |
| [0008](decisions/0008-read-only-demonstration.md) | Fail-closed read-only guard |

## References

- [Angular version compatibility](https://angular.dev/reference/versions) and [zoneless guide](https://angular.dev/guide/zoneless)
- [EF Core SQLite limitations](https://learn.microsoft.com/en-us/ef/core/providers/sqlite/limitations) and [concurrency](https://learn.microsoft.com/en-us/ef/core/saving/concurrency)
- [ASP.NET Core validation](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/validation?view=aspnetcore-10.0)
- [OpenStreetMap tile usage policy](https://operations.osmfoundation.org/policies/tiles/)
- [Codex GitHub review](https://developers.openai.com/codex/integrations/github)
