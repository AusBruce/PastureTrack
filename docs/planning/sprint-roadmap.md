# PastureTrack – Sprint Roadmap

Related: [Product backlog](product-backlog.md) · [Product requirements](../product/product-requirements.md) · [GitHub workflow](../engineering/github-workflow.md)

This is a plan for one engineer. Sprints are ordered by dependency and have no fixed dates or committed velocity.

## Common Definition of Done

Every sprint also requires that:

- Acceptance criteria for its issues are met and checked.
- Business-critical behaviour has automated tests that pass.
- Affected UI meets the responsive, accessibility and UI state expectations (NFR-002, NFR-004, NFR-006).
- CI passes, once PT-006 is complete.
- Changes reach `main` through a Pull Request that a human has approved and merged (except the bootstrap below).
- Documentation matches what was built.
- Changes are reviewed, with no secrets committed.

## Delivery workflow

The project uses GitHub Flow, one branch and one Pull Request per ticket. The step-by-step rules are in [CLAUDE.md](../../CLAUDE.md).

| Stage | Workflow |
| --- | --- |
| PT-000 | Accepted by the Product Owner; published by the bootstrap. |
| PT-001 | Accepted; published by the bootstrap. |
| PT-002 | Repository setup, issues, GitHub Flow, PR template and configuration, including the `main` bootstrap. |
| PT-003 to PT-005 | Dedicated branch, local validation, scoped commits, push and Pull Request, when authorised by the ticket prompt. |
| PT-006 | Adds GitHub Actions continuous integration. |
| After PT-006 | Full Pull Request workflow with automated CI. |

**Bootstrap exception (used):** PT-002 created `main` from the accepted documentation (commit `fb51fa5`) and pushed it to `origin` with authorisation. This was the only permitted direct push to `main`; all later changes use Pull Requests.

**Planned CI responsibilities (PT-006):** dependency restoration; frontend build, linting and automated tests; backend build and automated tests; relevant integration tests; Pull Request status checks.

Deployment automation is separate from CI (PT-027) and runs only with explicit authorisation.

## Sprint 0 – Project inception and engineering foundation

| Item | Detail |
| --- | --- |
| Goal | Agree what will be built and set up a sound base to build it. |
| Capabilities | Requirements, architecture decisions, repository, empty applications, quality standards, CI. |
| Deliverables | Product and planning documents, architecture record, GitHub project, Angular and Web API skeletons, CI workflow. |
| Learning objectives | Requirements analysis, traceability, architectural decision making, pipeline basics. |
| Demonstrable outcomes | A pull request is built and tested automatically. |
| Dependencies | None. |
| Definition of Done | PT-000 to PT-006 accepted; both skeletons build and test in CI. |

## Sprint 1 – Application shell, navigation and layout

| Item | Detail |
| --- | --- |
| Goal | Provide the frame that all features live in. |
| Capabilities | Routing, navigation, responsive layout, theming, not-found and error handling. |
| Deliverables | Application shell with placeholder feature areas (PT-007). |
| Learning objectives | Standalone components, Angular Router, lazy loading, Angular Material, SCSS, accessibility. |
| Demonstrable outcomes | Navigate the shell on desktop, tablet and mobile using pointer or keyboard. |
| Dependencies | Sprint 0. |
| Definition of Done | All main routes reachable; layout checked at target widths. |

## Sprint 2 – Dashboard, KPIs, mock data and SQLite

| Item | Detail |
| --- | --- |
| Goal | Show a meaningful farm overview from persisted simulated data. |
| Capabilities | Domain data, seed data, KPI and device health views (FR-001, FR-002). |
| Deliverables | SQLite store, API endpoints, dashboard (PT-008 to PT-010). |
| Learning objectives | Entity Framework Core, HttpClient, Signals and computed state. |
| Demonstrable outcomes | Dashboard reflects 500+ seeded animals. |
| Dependencies | Sprint 1. |
| Definition of Done | FR-001 and FR-002 criteria met; uniqueness rules enforced and tested. |

## Sprint 3 – Livestock and device management

| Item | Detail |
| --- | --- |
| Goal | Let users find and inspect animals and collars. |
| Capabilities | Lists, details, search, filter, sort, pagination (FR-005 to FR-007); livestock registration, update and archiving; collar registration, assignment and history (FR-019 to FR-023). |
| Deliverables | Livestock and device features (PT-011 to PT-013, PT-030 to PT-034). |
| Learning objectives | Server-side querying, RxJS operators for search, typed Reactive Forms. |
| Demonstrable outcomes | Register an animal and a collar, assign them, review health and history, then archive. |
| Dependencies | Sprint 2. Questions Q10 to Q13 should be decided first. |
| Definition of Done | FR-005 to FR-007, FR-019, FR-021 and FR-022 criteria met with 500+ records (AC-022.5 follows in Sprint 4); BR-001 to BR-004 tested; FR-020 and FR-023 met or explicitly deferred. |

## Sprint 4 – Farm map and GPS visualisation

| Item | Detail |
| --- | --- |
| Goal | Show where animals are and have been. |
| Capabilities | Map, markers, seeded boundaries, telemetry simulation, movement history (FR-003, FR-004, FR-010, FR-015). |
| Deliverables | Map feature and simulator (PT-014 to PT-017). |
| Learning objectives | Mapping library integration, geographic data, background processing. |
| Demonstrable outcomes | Simulated animals move; an animal's path can be reviewed. |
| Dependencies | Sprints 2 and 3. |
| Definition of Done | Must Have criteria met; stale locations identified; FR-015 met or explicitly deferred. |

## Sprint 5 – Paddock management and reactive forms

| Item | Detail |
| --- | --- |
| Goal | Let managers control grazing areas and assignments. |
| Capabilities | Paddock CRUD and livestock assignment (FR-008, FR-009). |
| Deliverables | Paddock editor and assignment workflow (PT-018, PT-019). |
| Learning objectives | Complex typed forms, custom validators, client and server validation, concurrency. |
| Demonstrable outcomes | Create a paddock, assign animals and see deletion protection. |
| Dependencies | Sprint 4. |
| Definition of Done | FR-008 and FR-009 criteria met (AC-008.6 and AC-009.5 follow in PT-020); BR-005 and BR-011 tested. |

## Sprint 6 – Real-time monitoring and alerts

| Item | Detail |
| --- | --- |
| Goal | Detect problems and support the response. |
| Capabilities | Breach, battery and offline detection, acknowledgement, live updates, thresholds (FR-011 to FR-014, FR-017). |
| Deliverables | Rule evaluation and alert features (PT-020 to PT-024). |
| Learning objectives | Domain logic design, SignalR, RxJS streams, time-dependent testing. |
| Demonstrable outcomes | A simulated breach raises one alert live, is acknowledged and later resolves. |
| Dependencies | Sprints 4 and 5. |
| Definition of Done | FR-011 to FR-013 criteria and BR-006 to BR-010, BR-013 and BR-014 tests pass; Should Have items met or explicitly deferred. |

## Sprint 7 – Testing, performance, CI/CD and deployment

| Item | Detail |
| --- | --- |
| Goal | Verify quality and prepare a demonstrable release. |
| Capabilities | End-to-end tests, performance and accessibility verification, delivery pipeline, read-only public mode (DA-001), optional deployment. |
| Deliverables | Playwright suite, recorded measurements, release workflow, updated README (PT-025 to PT-027, PT-035). |
| Learning objectives | Playwright, profiling, continuous delivery, Azure basics. |
| Demonstrable outcomes | A reviewer can run or visit the application and see test and measurement evidence. |
| Dependencies | Sprint 6. PT-006 provides the initial CI that this sprint extends. |
| Definition of Done | NFR targets measured and reported honestly; release process documented; DA-001 verified before any unauthenticated public deployment. |

## Sprint 8 – Azure demonstration

| Item | Detail |
| --- | --- |
| Goal | A public, read-only demonstration at the lowest practical recurring cost. |
| Capabilities | Infrastructure in code, deployment with OpenID Connect, telemetry retention, deployment verification. |
| Deliverables | Bicep, scripts, deployment workflow, public address, documentation (PT-036 to PT-040). |
| Learning objectives | Azure Container Apps, Bicep, workload identity federation, cost control. |
| Demonstrable outcomes | A visitor can open the demonstration over HTTPS without signing in. |
| Dependencies | Sprint 7; DA-001. |
| Definition of Done | Deployed and verified from outside, scale to zero observed, results documented. |

## Unscheduled

FR-016 (CSV export, PT-028) and FR-018 (authentication and roles, PT-029) are Could Have items. Schedule them only if capacity allows.
