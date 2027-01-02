# CLAUDE.md

## Project context

PastureTrack is a Smart Farm Operations Portal for Australian livestock farms: a portfolio project built by one engineer. All livestock and GPS data is simulated; no physical hardware is controlled.

Current state: Sprint 8; Azure Container Apps infrastructure and an OIDC deployment workflow for a read-only public demonstration with 24-hour telemetry retention (not yet deployed); Playwright journeys, recorded performance and accessibility, the read-only demonstration mode (DA-001) and release packaging (container, archive, manual release workflow); application shell in `frontend/` with livestock, alert and collar health counts on the dashboard, the livestock and collar device lists and detail pages, livestock and collar registration and editing, collar assignment, replacement, removal and history, livestock archiving, the farm map with paddock boundaries, movement history, simulator controls, paddock creation, editing and retirement, livestock paddock assignment, the alert centre with acknowledgement, alert threshold settings, and live updates; boundary breach, low battery and offline detection; domain model, SQLite database, simulated seed data, telemetry ingestion and simulator, and `GET /api/v1/dashboard`, `/livestock`, `/livestock/{id}`, `/livestock/{id}/movements`, `/devices`, `/devices/{id}`, `/device-assignments`, `/paddocks`, `/paddocks/{id}`, `/map/positions`, `/map/paddocks`, `/config`, `/simulator`, `/capabilities`, `/alerts` and `/settings/thresholds`, the `/hubs/monitoring` SignalR hub, `POST /api/v1/alerts/{id}/acknowledge`, `PUT /api/v1/settings/thresholds`, `POST`/`PUT` for livestock and devices, `POST /api/v1/livestock/{id}/archive`, `POST /api/v1/device-assignments` with `/{id}/end`, `POST`/`PUT`/`DELETE` for paddocks, `POST /api/v1/paddock-assignments` with `/end` and `/{id}/end`, and `POST /api/v1/simulator/{start,stop,scenarios}` (all writes Development only, enforced by one guard), plus `/health/ready` in `backend/`; ticket status is tracked in GitHub Issues and the project board. Update this line as the project progresses.

## Technology stack

Decided in PT-001; see `docs/architecture/`. Installed so far: what `frontend/package.json` and `backend/` projects declare.

- Frontend: Angular 22 (standalone, zoneless, OnPush), TypeScript 6.0 strict, Signals, RxJS 7.8, typed Reactive Forms, Angular Material, SCSS, Leaflet 1.9, Vitest
- Backend: ASP.NET Core Minimal APIs (.NET 10), EF Core 10, SQLite, SignalR, NetTopologySuite, xUnit
- Engineering: GitHub Issues, Projects and Actions; Playwright; Azure Container Apps and Bicep for the demonstration

Pin these majors. Do not take "latest" for TypeScript, EF Core or `@microsoft/signalr`.

## Frontend commands

Run from `frontend/` with Node.js 24.15 or later (24 LTS). Use the project's CLI (`npx ng`), not a global one.

- Install: `npm ci`
- Serve: `npm start` (http://localhost:4200/; forwards `/api` to the backend on port 5228)
- Build: `npm run build`
- Test: `npm test -- --watch=false`
- Browser journeys: `scripts/e2e.sh` from the repository root (builds both; `--no-build` reuses them); timings: `npm run perf`

## Backend commands

Run from `backend/` with the .NET 10 SDK.

- Restore: `dotnet restore --locked-mode` (after changing packages, run `dotnet restore` and commit the lock files)
- Build: `dotnet build -c Release`
- Run: `dotnet run --project src/PastureTrack.Api` (http://localhost:5228/health)
- Test: `dotnet test -c Release`
- Seed: `dotnet run --project src/PastureTrack.Api -- seed` (empty database only)
- Migrations: `dotnet tool restore`, then `dotnet ef migrations add <Name> --project src/PastureTrack.Api --output-dir Infrastructure/Persistence/Migrations`; see `docs/engineering/database-and-seeding.md`

## Quality commands

Run `scripts/quality.sh` from the repository root before committing (`--fix` applies formatting). It does not run tests. Conventions, including `BR-nnn` in business rule tests, are in `docs/engineering/code-quality.md`.

## Continuous integration

`.github/workflows/ci.yml` runs the `frontend`, `backend`, `secrets` and `e2e` checks on Pull Requests and `main`. It reuses `scripts/quality.sh` and `scripts/e2e.sh`. Its `infra` check lints the workflows and Bicep and builds and smoke-tests the image. Keep the job IDs, pin actions by commit SHA and never add deployment or secrets to it. `release.yml` runs by hand only and publishes and deploys nothing. `deploy.yml` runs by hand, from `main` only, and is the only workflow that deploys.

## Architecture rules

- Business rules live in `PastureTrack.Domain`, which has no ASP.NET, EF Core or SignalR dependency.
- Vertical slices; use `DbContext` directly. No repository, MediatR, AutoMapper or NgRx without an approved reason.
- Frontend features never import each other.
- Signals hold state; RxJS handles events over time.
- `GET` never changes data; the SignalR hub has no client-callable methods.
- Breach detection happens only on the backend.
- `LiveRevision` changes in the same transaction as the state it describes.
- Writable mode is accepted only in `Development`; anything else needs an approved architecture decision.

## Documentation

- Requirements: `docs/product/product-requirements.md`
- Business rules: `docs/product/business-rules.md`
- Glossary: `docs/product/glossary.md`
- Backlog index: `docs/planning/product-backlog.md` (status and acceptance criteria are in GitHub Issues)
- GitHub workflow: `docs/engineering/github-workflow.md`
- Roadmap: `docs/planning/sprint-roadmap.md`
- Database and seeding: `docs/engineering/database-and-seeding.md`
- Dashboard API: `docs/engineering/dashboard-api.md`
- Livestock list, detail and writes: `docs/engineering/livestock-api.md`
- Device list, detail and writes: `docs/engineering/devices-api.md`
- Collar assignment and history: `docs/engineering/assignments-api.md`
- Farm map, paddock display and movement history: `docs/engineering/map-api.md`
- Paddocks and paddock assignment: `docs/engineering/paddocks-api.md`
- Telemetry simulator and ingestion: `docs/engineering/telemetry.md`
- Alerts and thresholds: `docs/engineering/alerts.md`
- Live updates: `docs/engineering/live-updates.md`
- End-to-end tests and rule traceability: `docs/engineering/end-to-end-testing.md`, `business-rule-traceability.md`
- Performance and accessibility: `docs/engineering/performance.md`, `accessibility.md`
- Release, deployment and demonstration: `docs/engineering/release.md`, `demo-guide.md`
- Azure demonstration, cost and clean-up: `docs/engineering/azure-deployment.md`
- Design system: `docs/design/design-system.md` (use its tokens; do not hard-code colours or style Material internals)
- Architecture: `docs/architecture/architecture-overview.md`, `frontend-architecture.md`, `backend-architecture.md`, `testing-strategy.md`
- Decision records: `docs/architecture/decisions/`

## Workflow

- Work is issue-driven: one issue (PT-nnn) per development task.
- GitHub is the source of ticket status. Set the issue to In progress when starting; open the Pull Request as draft and mark it ready after local validation; include `Closes #<issue number>`. Never set Done by hand.
- Read the issue, its requirements and business rules before implementing.
- Stay in scope. Do not start other issues or future sprint work.
- Raise gaps or conflicting requirements instead of silently choosing.
- Avoid unrelated refactoring.
- Follow the Git workflow below.

## Git workflow (GitHub Flow)

For each implementation ticket:

1. Read the GitHub issue and its acceptance criteria.
2. Inspect the repository and working tree.
3. Start from an up-to-date `main` branch.
4. Create a dedicated branch for the ticket.
5. Implement only the approved scope.
6. Add or update relevant automated tests.
7. Run the applicable local validation, build, lint and test commands.
8. Review the complete Git diff.
9. Commit only changes relevant to the ticket.
10. Push the dedicated branch to `origin`.
11. Create a Pull Request targeting `main`.
12. Link the Pull Request to the issue.
13. Check GitHub Actions results when CI is available.
14. Investigate and fix ticket-related CI failures; report unrelated ones.
15. Report the Pull Request URL, validation results and outstanding concerns.
16. Stop and wait for human review and merge.

### Permissions

- A ticket prompt that grants it provides standing permission for routine branch creation, scoped commits, pushes to that ticket's branch and creating its Pull Request.
- This file does not grant that permission. Without it, do not commit, push or create a Pull Request.
- PT-000 to PT-002 have their own arrangements; see `docs/planning/sprint-roadmap.md` (Delivery workflow).

### Never

- Push directly to `main` (sole exception: the authorised bootstrap in PT-002).
- Merge a Pull Request or force-push without explicit approval.
- Deploy without explicit authorisation.
- Commit secrets or sensitive configuration.
- Include unrelated working tree changes or modify unrelated tickets.
- Bypass failing checks, or weaken tests to make CI pass.
- Fabricate test or CI results.

### Conventions

Use Conventional Commits. Branches are `<type>/PT-XXX-short-description`, where type is `feature`, `fix`, `docs`, `chore` or `ci`.

Examples:

- Commit: `feat(livestock): implement livestock registration (PT-030)`
- PR title: `[PT-030] Implement livestock registration`

## Engineering guidelines

- Prefer simple, maintainable solutions; avoid unnecessary abstractions.
- Use strict TypeScript.
- Use Angular Signals for synchronous reactive state.
- Use RxJS for asynchronous streams where appropriate.
- Follow accessibility (WCAG 2.2 AA) and responsive design practices.
- Provide loading, error, empty and recovery states.
- Validate input on both client and server.
- Any unauthenticated public deployment must be read-only, enforced by the backend (DA-001).
- Do not treat open questions as approved requirements. Do not add consecutive-sample, debounce or delay rules to BR-008.
- Store timestamps in UTC.
- Add tests for business-critical behaviour, including boundary values; reference rule IDs (BR-nnn).

## Integrity and safety

- Keep documentation aligned with the implementation; separate planned from implemented.
- Never fabricate test results, performance figures or completed features. Report what was actually run.
- Never commit secrets.
- Use Australian English in documentation.
