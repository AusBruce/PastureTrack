# PastureTrack

[![CI](https://github.com/AusBruce/PastureTrack/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/AusBruce/PastureTrack/actions/workflows/ci.yml)

**Smart Farm Operations Portal** for Australian livestock farms: where is every animal, is it where it should be, and which GPS collars need attention?

An original portfolio project by one engineer, built with Angular and ASP.NET Core. **All farms, animals, collars and positions are simulated.** It is not connected to real animals or hardware and must not be relied on for animal welfare, safety or farm decisions.

![Farm map with an animal selected](docs/images/farm-map.png)

## The problem

Livestock spread across a large property makes everyday questions slow to answer. PastureTrack brings locations, virtual paddock boundaries, collar health and alerts into one place, updating as things happen. It controls no hardware.

## What it does

| Area | Capability |
| --- | --- |
| Dashboard | Livestock, alert and collar health figures |
| Livestock and collars | Register, edit, search, filter, sort; assign, replace and remove collars with history; archive |
| Map and history | Positions and paddock boundaries; stale positions marked; movement history over a date range |
| Paddocks | Draw or type boundaries, retire, move one or many animals |
| Alerts | Boundary breach, low battery and offline; acknowledgement; automatic resolution; adjustable thresholds |
| Live | Open pages update over SignalR, and recover after a lost connection |
| Demonstration | A read-only mode enforced by the server, with a simulator that keeps running |

Not built: CSV export (PT-028), and sign-in with roles (PT-029). The Azure deployment is prepared; no public address is published yet.

| Dashboard | Alerts |
| --- | --- |
| ![Dashboard](docs/images/dashboard.png) | ![Alert centre](docs/images/alerts.png) |

| Livestock | Paddock editor |
| --- | --- |
| ![Livestock list](docs/images/livestock.png) | ![Paddock boundary editor](docs/images/paddock-editor.png) |

| Collar | On a phone |
| --- | --- |
| ![Collar health and location](docs/images/device.png) | <img src="docs/images/mobile-dashboard.png" alt="Dashboard on a phone" width="240"> <img src="docs/images/mobile-alerts.png" alt="Alerts on a phone" width="240"> |

Screenshots are of the application with seeded data; background map tiles are left out.

## Architecture

```mermaid
flowchart LR
  subgraph Browser
    UI[Angular application<br/>Signals + RxJS]
  end
  subgraph Server["ASP.NET Core, one instance"]
    Guard[Read-only guard]
    API[Minimal APIs]
    Hub[SignalR hub<br/>server to client only]
    Sim[Simulator]
    Mon[Offline monitor]
    Ingest[Telemetry ingestion]
    Rules[Domain rules<br/>no framework dependencies]
    DB[(SQLite)]
  end
  UI -- REST --> Guard --> API --> Rules
  API --> DB
  Sim --> Ingest --> Rules
  Ingest --> DB
  Mon --> Rules
  Mon --> DB
  API -. after commit .-> Hub
  Ingest -. after commit .-> Hub
  Mon -. after commit .-> Hub
  Hub -- "something changed" --> UI
```

A modular monolith with vertical slices. Details: [architecture overview](docs/architecture/architecture-overview.md), [frontend](docs/architecture/frontend-architecture.md), [backend](docs/architecture/backend-architecture.md) and the [decision records](docs/architecture/architecture-overview.md#architecture-decision-records).

### Signals and RxJS

Signals hold state and what is derived from it; views are standalone, zoneless and `OnPush`. RxJS handles what happens over time: debounced search, cancelling a superseded request, ignoring a second submission, coalescing notices and reconnecting with back-off. Forms are typed Reactive Forms.

### Real time

The hub only announces; the REST API remains the source of truth. A notice leads to a read, revisions stop an older answer replacing a newer one, and a periodic read catches anything missed. [Live updates](docs/engineering/live-updates.md).

### Geofencing and telemetry ownership

The server alone decides whether an animal is inside its paddock (NetTopologySuite; on the fence counts as inside). A reading belongs to whoever wore the collar **when it was recorded**, so a late upload cannot move the wrong animal, and stale or older readings raise and resolve nothing. [Telemetry](docs/engineering/telemetry.md), [map](docs/engineering/map-api.md).

### Alert lifecycle

One active alert per condition and subject. Open → acknowledged (still active) → resolved when the condition clears; a recurrence is a new episode. [Alerts](docs/engineering/alerts.md).

### Transactions and concurrency

Each change is one SQLite transaction that checks its preconditions inside it; unique indexes are the last line. Edits carry a version and assignments the identity they replace, so a stale confirmation is refused. The live revision moves in the same transaction, and notices are sent only after commit.

## Technology

| Layer | Versions in use |
| --- | --- |
| Frontend | Angular 22.3, TypeScript 6.0 strict, RxJS 7.8, Angular Material, Leaflet 1.9.4, `@microsoft/signalr` 10, Vitest 5 |
| Backend | .NET SDK 10.0.405, ASP.NET Core Minimal APIs, EF Core 10 with SQLite, SignalR, NetTopologySuite, xUnit |
| Quality and delivery | Playwright 1.66, axe-core 4, GitHub Actions, gitleaks, Docker |

## Run it locally

Needs Node.js 24.15 or later in the 24 line and the .NET 10 SDK (10.0.405 or a later feature band). No database server or secrets.

```sh
# Terminal 1: the API, on http://localhost:5228
cd backend
dotnet restore --locked-mode
dotnet run --project src/PastureTrack.Api -- seed   # once; only fills an empty database
dotnet run --project src/PastureTrack.Api

# Terminal 2: the application, on http://localhost:4200
cd frontend
npm ci
npm start
```

**Simulator:** on the Farm map, choose an interval and **Start**. Select an animal to make its collar leave its paddock, run low or stop reporting. It is stopped until you start it, and it grows the database while it runs. The [demonstration guide](docs/engineering/demo-guide.md) is a three to five minute walk-through.

Local settings in `Development` accept changes. Seeding, schema and reset: [database and seeding](docs/engineering/database-and-seeding.md).

## Tests and quality

| Task | Command (from the repository root) |
| --- | --- |
| Frontend unit tests | `cd frontend && npm test -- --watch=false` |
| Domain and API tests (real SQLite) | `cd backend && dotnet test -c Release` |
| Browser journeys and accessibility scans | `cd frontend && npx playwright install chromium` once, then `scripts/e2e.sh` |
| Timings | `scripts/e2e.sh` once, then `cd frontend && npm run perf` |
| Format, lint, analyzers, secrets | `scripts/quality.sh` (secrets need [gitleaks](https://github.com/gitleaks/gitleaks)) |

Browser tests run the production build against a throwaway database with map tiles stubbed: [end-to-end testing](docs/engineering/end-to-end-testing.md). Which test checks which rule: [traceability](docs/engineering/business-rule-traceability.md).

## Read-only demonstration mode

A server is read-only unless it is in `Development` **and** told otherwise. Every method but `GET`, `HEAD` and `OPTIONS` is refused with `403` before routing, except three exact SignalR transport requests; asking to write anywhere else stops the server from starting. The application shows a banner and hides change actions. [Enforcement rules](docs/architecture/architecture-overview.md#read-only-enforcement-da-001).

## Release package

```sh
docker build -t pasturetrack .
docker run --rm -p 8080:8080 -v pasturetrack-data:/data pasturetrack   # http://localhost:8080
scripts/smoke.sh http://localhost:8080
```

`scripts/release.sh <version>` builds a versioned archive instead. Configuration, database lifecycle and rollback: [release and deployment](docs/engineering/release.md).

## Azure demonstration

One read-only container on Azure Container Apps, scaling from zero to one replica, with a disposable SQLite database that each new replica creates and seeds, and a rolling 24 hours of simulated telemetry. Infrastructure is [Bicep](infra/); GitHub Actions publishes the image and deploys it by digest, signing in with OpenID Connect and no stored client secret. Setup, deployment, cost controls, cold starts, rollback and clean-up: [Azure demonstration](docs/engineering/azure-deployment.md).

## GitHub Actions

| Workflow | When | Does |
| --- | --- | --- |
| [CI](.github/workflows/ci.yml): `frontend`, `backend`, `secrets`, `e2e`, `infra` | Pull Requests, `main`, on demand | Build, lint, analyzers, all tests, browser journeys, secret scan, workflow and Bicep lint, image smoke test |
| [Release](.github/workflows/release.yml) | By hand only | Tests, builds and smoke-tests a versioned archive and image. Publishes and deploys nothing |
| [Deploy demo](.github/workflows/deploy.yml) | By hand, `main` only | Publishes the image and deploys the public demonstration |

If a run fails, `gh run view <run-id> --log-failed`, then reproduce with the commands above. Failed browser runs keep their report.

## Performance and accessibility

On an Apple M2 laptop with Chrome 159 and 520 animals (method and full figures in [performance](docs/engineering/performance.md)):

| Measure | Result | Target |
| --- | --- | --- |
| Dashboard figures, cold cache, median of 5 | 106 ms | under 2 s |
| Search as typed, including 300 ms debounce | 328 ms median | within 500 ms |
| Filters, sorting and paging on screen | about 35 ms | within 500 ms |
| Initial bundle | 487.68 kB | 500 kB warning |

Accessibility: axe reports no violations on any page at six widths from 1440 to 320 px, and keyboard paths are tested. **Screen readers, physical devices and other browsers have not been tested**, so WCAG conformance is not claimed: [accessibility](docs/engineering/accessibility.md).

## Known limitations

- One instance only: SQLite and an in-memory SignalR hub.
- No sign-in, so writing exists only in local `Development`.
- Outside the demonstration nothing is deleted: a running simulator adds telemetry until the database is removed. The container keeps 24 hours.
- The demonstration has one replica, no durable data, a cold start after idle time and no rate limiting.
- The offline, freshness and history-gap settings are proposed demonstration values.
- Paddock, assignment, history and settings pages do not refresh by themselves.
- A retired paddock cannot be restored, and boundaries cannot cross the 180th meridian.

## Possible next steps

Authentication and roles, CSV export, monitoring and rate limiting for a deployment, marker clustering, and testing with screen readers and on devices.

## Documentation

| Document | Contents |
| --- | --- |
| [Product requirements](docs/product/product-requirements.md), [business rules](docs/product/business-rules.md), [glossary](docs/product/glossary.md) | What it should do |
| [Backlog](docs/planning/product-backlog.md), [roadmap](docs/planning/sprint-roadmap.md), [project board](https://github.com/users/AusBruce/projects/1) | Planning and status |
| [Testing strategy](docs/architecture/testing-strategy.md), [design system](docs/design/design-system.md) | Approach |
| [Dashboard](docs/engineering/dashboard-api.md), [livestock](docs/engineering/livestock-api.md), [devices](docs/engineering/devices-api.md), [assignments](docs/engineering/assignments-api.md), [map](docs/engineering/map-api.md), [paddocks](docs/engineering/paddocks-api.md), [alerts](docs/engineering/alerts.md) | API contracts and rules |
| [GitHub workflow](docs/engineering/github-workflow.md), [code quality](docs/engineering/code-quality.md), [CLAUDE.md](CLAUDE.md) | How the work is done |

## Development workflow

Issue-driven GitHub Flow: branches and Pull Requests with CI checks, and human review and merge. Sprints 0 to 7 are in the [roadmap](docs/planning/sprint-roadmap.md).
