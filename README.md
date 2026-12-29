# PastureTrack

**Smart Farm Operations Portal** for Australian livestock farms (AgriTech / Livestock Management).

> **Status: Sprint 0 – project inception.** This repository currently contains documentation only. No application code has been written, and every feature below is planned.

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

Selected in PT-001. Nothing is installed yet; versions and reasons are in the [architecture overview](docs/architecture/architecture-overview.md#technology-stack).

| Layer | Choices |
| --- | --- |
| Frontend | Angular 22 (standalone, zoneless), TypeScript 6.0 strict, Signals, RxJS, typed Reactive Forms, Angular Router, HttpClient, Angular Material, SCSS, Leaflet |
| Backend | ASP.NET Core Web API on .NET 10, Entity Framework Core, SQLite, SignalR, simulated GPS telemetry |
| Engineering | GitHub, Issues, Projects, Actions, Vitest, xUnit, Playwright; Azure as a future deployment option |

## Project status

| Item | State |
| --- | --- |
| Current sprint | Sprint 0 – Project Inception & Engineering Foundation |
| Ticket status | [Project board](https://github.com/users/AusBruce/projects/1) and [issues](https://github.com/AusBruce/PastureTrack/issues) |
| Application code | Not started |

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
| [Decision records](docs/architecture/architecture-overview.md#architecture-decision-records) | ADR 0001 to 0008 |
| [GitHub workflow](docs/engineering/github-workflow.md) | Statuses, Pull Requests, repository and board settings |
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

Issue-driven GitHub Flow: one branch and Pull Request per ticket, with human review and merge. CI is planned in PT-006. See the [delivery workflow](docs/planning/sprint-roadmap.md#delivery-workflow).

## Simulated data disclaimer

All farms, livestock, devices, locations and telemetry in PastureTrack are **simulated**. The application is a demonstration project. It is not connected to real animals or hardware and must not be relied on for animal welfare, safety or farm operational decisions.
