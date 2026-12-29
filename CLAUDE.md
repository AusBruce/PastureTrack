# CLAUDE.md

## Project context

PastureTrack is a Smart Farm Operations Portal for Australian livestock farms: a portfolio project built by one engineer. All livestock and GPS data is simulated; no physical hardware is controlled.

Current state: Sprint 0, documentation only; PT-000 accepted, PT-001 not started. Update this line as the project progresses.

## Proposed technology stack

Proposals until PT-001 records the decisions.

- Frontend: Angular (standalone components), TypeScript strict, Signals, RxJS, typed Reactive Forms, Router, HttpClient, Angular Material, SCSS, Leaflet or similar
- Backend: ASP.NET Core Web API (.NET 10), Entity Framework Core, SQLite, SignalR
- Engineering: GitHub Issues, Projects and Actions; unit and integration tests; Playwright; Azure as a future option

## Documentation

- Requirements: `docs/product/product-requirements.md`
- Business rules: `docs/product/business-rules.md`
- Glossary: `docs/product/glossary.md`
- Backlog: `docs/planning/product-backlog.md`
- Roadmap: `docs/planning/sprint-roadmap.md`

## Workflow

- Work is issue-driven: one issue (PT-nnn) per development task.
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
