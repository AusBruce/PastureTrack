# PastureTrack

[![CI](https://github.com/AusBruce/PastureTrack/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/AusBruce/PastureTrack/actions/workflows/ci.yml)

**Smart Farm Operations Portal** for Australian livestock farms (AgriTech / Livestock Management).

> **Status: Sprint 6 – real-time monitoring and alerts.** The dashboard shows livestock, alert and collar health counts; animals and GPS collars can be listed and opened; a farm map shows where the herd was last seen with its paddock boundaries; and each animal's movement history can be drawn for a date range. When the API runs locally in Development, animals and collars can be registered, edited and assigned, animals archived, paddocks drawn, edited and retired, animals moved between them, alerts acknowledged, alert thresholds changed, and a simulator started that reports collar positions and batteries. The server raises and resolves boundary breach, low battery and offline alerts, and open pages update without a refresh. All data is simulated and kept in SQLite, behind an ASP.NET Core Web API. The remaining features below are planned.

## Project overview

PastureTrack is an original portfolio project by a single engineer. It is designed to demonstrate professional Angular development, practical business logic, reactive programming and enterprise software engineering practices.

## Business problem

Livestock can be spread across large properties, which makes it slow to answer everyday questions:

- Where is each animal, and is it in the paddock it should be in?
- Which GPS collars have a low battery or have stopped reporting?
- Which problems need attention now, and has anyone picked them up?

## Proposed solution

A centralised web application where farm managers and operators can monitor livestock locations, virtual paddock boundaries, GPS collar health and operational alerts, and manage grazing areas.

PastureTrack does not control physical livestock hardware.

## Planned features

| Area | Planned capability | Priority |
| --- | --- | --- |
| Dashboard | Livestock totals, operational KPIs, collar connectivity and battery health | Must Have |
| Livestock | Records, details, search, filter, sort and pagination | Must Have |
| Devices | GPS collar list and health information | Must Have |
| Map | Livestock positions and virtual paddock boundaries | Must Have |
| Paddocks | Create, edit and delete paddocks; assign livestock | Must Have |
| Records | Register and update livestock and collars; assign and unassign collars | Must Have |
| Record history | Archive livestock; view past collar assignments | Should Have |
| Monitoring | Simulated telemetry, boundary breach, low battery and offline alerts with acknowledgement | Must Have |
| Real time and history | Live telemetry updates, movement history, configurable alert thresholds | Should Have |
| Reporting and access | CSV export, authentication and role-based permissions | Could Have |

## Demonstration access (planned)

| Environment | Access |
| --- | --- |
| Local development | Normal functionality with simulated data |
| Public portfolio demonstration | Read-only, enforced by the backend as well as the frontend |

See [deployment and access requirements](docs/product/product-requirements.md#13-deployment-and-access-requirements). No public demonstration exists yet.

## Technology stack

Selected in PT-001. Installed so far: what `frontend/package.json` and the `backend/` projects declare; versions and reasons are in the [architecture overview](docs/architecture/architecture-overview.md#technology-stack).

| Layer | Choices |
| --- | --- |
| Frontend | Angular 22 (standalone, zoneless), TypeScript 6.0 strict, Signals, RxJS, typed Reactive Forms, Angular Router, HttpClient, Angular Material, SCSS, Leaflet |
| Backend | ASP.NET Core Web API on .NET 10, Entity Framework Core, SQLite, SignalR, simulated GPS telemetry |
| Engineering | GitHub, Issues, Projects, Actions, Vitest, xUnit, Playwright; Azure as a future deployment option |

## Frontend development

The Angular application is in [frontend/](frontend/).

**Prerequisites:** Node.js 24.15 or later in the 24 LTS line, and npm. Verified with Node.js 24.24.0, npm 11.21.3, Angular 22.3.4, Angular CLI 22.3.2, TypeScript 6.0.3 and Vitest 5.1.2. No global Angular CLI is needed. With nvm, run `nvm use` in `frontend/`.

Run these from `frontend/`:

| Task | Command |
| --- | --- |
| Install dependencies from the lock file | `npm ci` |
| Start the development server at http://localhost:4200/ | `npm start` |
| Production build, written to `dist/pasturetrack/` | `npm run build` |
| Run unit tests once | `npm test -- --watch=false` |

npm 11.21 may warn that some packages have unapproved install scripts. The build and tests above passed without approving them.

The application opens on the Farm overview at `/dashboard`, with areas for Livestock, Devices, Farm Map, Paddocks, Alerts and Settings. The Farm overview shows livestock, alert and collar health counts from the API; Livestock lists the animals and opens one in detail; Devices does the same for GPS collars; Farm Map shows positions and paddock boundaries; Paddocks creates, edits and retires paddocks and moves animals between them; Alerts lists and acknowledges boundary, battery and offline alerts; Settings holds the two alert thresholds. Open pages update as the server reports changes. To see figures, seed the database and start the API (see [backend development](#backend-development)) before `npm start`; the development server forwards `/api` to it. See the [design system](docs/design/design-system.md).

## Backend development

The Web API is in [backend/](backend/).

```text
backend/
├── PastureTrack.slnx
├── global.json, Directory.Build.props
├── src/
│   ├── PastureTrack.Api/          # Minimal API host
│   └── PastureTrack.Domain/       # domain model and business rules
└── tests/
    ├── PastureTrack.Api.Tests/    # API, database and seed tests
    └── PastureTrack.Domain.Tests/ # rule and dependency tests
```

**Prerequisite:** .NET SDK 10.0.405 or a later .NET 10 feature band (see `global.json`). Verified with SDK 10.0.405 and ASP.NET Core 10.0.16 on macOS. No database server or secrets are needed: data is held in a local SQLite file.

Run these from `backend/`:

| Task | Command |
| --- | --- |
| Restore from the lock files | `dotnet restore --locked-mode` |
| Build | `dotnet build -c Release` |
| Create and seed the local database | `dotnet run --project src/PastureTrack.Api -- seed` |
| Start the API (Development) | `dotnet run --project src/PastureTrack.Api` |
| Run unit and integration tests | `dotnet test -c Release` |

| URL | Response |
| --- | --- |
| http://localhost:5228/health | `200`, `text/plain`, body `Healthy` |
| http://localhost:5228/api/v1/dashboard | `200`, JSON counts; see [dashboard API](docs/engineering/dashboard-api.md) |
| http://localhost:5228/openapi/v1.json | OpenAPI document, Development only |

Seeding writes simulated data for a fictional farm, only into an empty database. Schema, migrations, regeneration and queries are in [database and seeding](docs/engineering/database-and-seeding.md).

Logs are JSON on the console with UTC timestamps. Error responses are Problem Details whose `traceId` matches the `TraceId` in the log entry's scopes.

## Code quality

Run from the repository root. Secret scanning needs gitleaks (`brew install gitleaks`).

| Task | Command |
| --- | --- |
| Check formatting, linting, static analysis and secrets | `scripts/quality.sh` |
| One area only | `scripts/quality.sh frontend`, `backend` or `secrets` |
| Apply automatic fixes | `scripts/quality.sh --fix` |

See [code quality and testing standards](docs/engineering/code-quality.md).

## Continuous integration

The [CI workflow](.github/workflows/ci.yml) checks that changes build, meet the quality rules, pass their tests and contain no detectable secrets. It runs on Pull Requests to `main`, on pushes to `main` and on demand. It does not deploy anything; delivery is planned separately (PT-027).

| Check | Does | Reproduce locally |
| --- | --- | --- |
| `frontend` | Install, Prettier, ESLint, import boundaries, production build, tests | In `frontend/`: `npm ci`, `npm run build`, `npm test -- --watch=false`; from the root: `scripts/quality.sh frontend` |
| `backend` | Locked restore, format check, build with analyzers, unit and integration tests | From the root: `scripts/quality.sh backend`; then in `backend/`: `dotnet test -c Release --no-build -- RunConfiguration.TreatNoTestsAsError=true` |
| `secrets` | gitleaks over the Git history | `scripts/quality.sh secrets` |

CI runs on Ubuntu with Node.js 24 (`frontend/.nvmrc`), the SDK from `backend/global.json` and gitleaks 8.30.1.

**If a run fails:** open the failed check on the Pull Request, or run `gh run view <run-id> --log-failed`, then reproduce the failing step with the command above. Fix the cause; do not skip or weaken the check.

## Project status

| Item | State |
| --- | --- |
| Current sprint | Sprint 6 – Real-time monitoring and alerts |
| Ticket status | [Project board](https://github.com/users/AusBruce/projects/1) and [issues](https://github.com/AusBruce/PastureTrack/issues) |
| Application code | Application shell in `frontend/` (PT-007); domain model, database and seed data in `backend/` (PT-008); dashboard livestock, alert and collar health counts (PT-009, PT-010); livestock list and detail (PT-011, PT-012); livestock registration and editing (PT-030); collar list and detail (PT-013); collar registration and label editing (PT-032); collar assignment, replacement and removal (PT-033); livestock archiving (PT-031); collar assignment history (PT-034); farm map (PT-014); paddock boundaries (PT-015); telemetry simulator and ingestion (PT-016); movement history (PT-017); paddock management (PT-018) and paddock assignment (PT-019); boundary breach, battery and offline alerts (PT-020, PT-021); alert centre (PT-022); live updates (PT-023); alert thresholds (PT-024) |
| Quality and CI | Local quality script (PT-005) and GitHub Actions CI (PT-006) |

## Documentation

| Document | Contents |
| --- | --- |
| [Product requirements](docs/product/product-requirements.md) | Vision, users, functional and non-functional requirements, scope, open questions |
| [Business rules](docs/product/business-rules.md) | Domain rules, rationale, edge cases and examples |
| [Glossary](docs/product/glossary.md) | Agricultural, technical and domain terms |
| [Product backlog](docs/planning/product-backlog.md) | Traceability index of tickets, issues and requirements |
| [Sprint roadmap](docs/planning/sprint-roadmap.md) | Sprint 0 to Sprint 7 |
| [Architecture overview](docs/architecture/architecture-overview.md) | System design, versions, security, traceability, risks |
| [Frontend architecture](docs/architecture/frontend-architecture.md) | Angular structure, Signals and RxJS |
| [Backend architecture](docs/architecture/backend-architecture.md) | Data model, API, real time, geofencing, alerts |
| [Testing strategy](docs/architecture/testing-strategy.md) | Test levels and rule mapping |
| [Design system](docs/design/design-system.md) | Colour, type, spacing, layout and accessibility |
| [Database and seeding](docs/engineering/database-and-seeding.md) | Schema, migrations, seed data and queries |
| [Dashboard API](docs/engineering/dashboard-api.md) | Contract, counting rules and consistency |
| [Farm map and movement history](docs/engineering/map-api.md) | Map, paddock and movement contracts, freshness, tiles, performance |
| [Telemetry](docs/engineering/telemetry.md) | Simulator, ingestion, attribution and storage growth |
| [Alerts and thresholds](docs/engineering/alerts.md) | Alert rules and lifecycle, offline monitor, API, demonstration and performance |
| [Live updates](docs/engineering/live-updates.md) | SignalR messages, reconnection, reconciliation and ordering |
| [Devices](docs/engineering/devices-api.md) | Collar contracts, health rules, device location and freshness, registration and label editing |
| [Paddocks and assignment](docs/engineering/paddocks-api.md) | Paddock and assignment contracts, boundary rules, retirement, concurrency |
| [Collar assignment and history](docs/engineering/assignments-api.md) | Assign, replace, remove and history contracts, rules and pages |
| [Livestock list and detail](docs/engineering/livestock-api.md) | Query parameters, filter and sort rules, detail contract, address state |
| [Decision records](docs/architecture/architecture-overview.md#architecture-decision-records) | ADR 0001 to 0008 |
| [GitHub workflow](docs/engineering/github-workflow.md) | Statuses, Pull Requests, repository and board settings |
| [Code quality](docs/engineering/code-quality.md) | Lint, format, analysis, testing conventions, rule traceability, secrets |
| [CLAUDE.md](CLAUDE.md) | Working instructions for AI-assisted development |

## Development roadmap

| Sprint | Focus |
| --- | --- |
| 0 | Project inception and engineering foundation |
| 1 | Angular application shell, navigation and layout |
| 2 | Dashboard, operational KPIs, mock data and SQLite integration |
| 3 | Livestock and device management |
| 4 | Interactive farm map and GPS visualisation |
| 5 | Virtual paddock management and reactive forms |
| 6 | Real-time monitoring and alert processing |
| 7 | Testing, performance optimisation, CI/CD and deployment |

## Development workflow

Issue-driven GitHub Flow: one branch and Pull Request per ticket, with CI checks and human review and merge. See the [delivery workflow](docs/planning/sprint-roadmap.md#delivery-workflow).

## Simulated data disclaimer

All farms, livestock, devices, locations and telemetry in PastureTrack are **simulated**. The application is a demonstration project. It is not connected to real animals or hardware and must not be relied on for animal welfare, safety or farm operational decisions.
