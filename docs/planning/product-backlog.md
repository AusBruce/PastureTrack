# PastureTrack – Product Backlog

Related: [Product requirements](../product/product-requirements.md) · [Business rules](../product/business-rules.md) · [Sprint roadmap](sprint-roadmap.md)

Story points are relative estimates. Points for Sprint 1 onwards are provisional and should be re-estimated during sprint planning.

## Epics

| Epic | Name |
| --- | --- |
| E0 | Engineering foundation |
| E1 | Application shell |
| E2 | Data and dashboard |
| E3 | Livestock and devices |
| E4 | Mapping and telemetry |
| E5 | Paddock management |
| E6 | Monitoring and alerts |
| E7 | Quality and release |
| E8 | Reporting and access |

## Sprint 0 (18 points)

| Issue | Title | Priority | Points | Dependencies | Status |
| --- | --- | --- | --- | --- | --- |
| PT-000 | Project Requirements & Product Definition | High | 2 | None | Done |
| PT-001 | Technical Architecture & Technology Selection | High | 3 | PT-000 | Done |
| PT-002 | GitHub Repository & Project Management Setup | High | 2 | PT-000 | Backlog |
| PT-003 | Angular Application Initialisation | High | 3 | PT-001, PT-002 | Backlog |
| PT-004 | ASP.NET Core Web API Initialisation | High | 3 | PT-001, PT-002 | Backlog |
| PT-005 | Code Quality & Development Standards | Medium | 2 | PT-003, PT-004 | Backlog |
| PT-006 | GitHub Actions CI Pipeline | Medium | 3 | PT-002, PT-003, PT-004, PT-005 | Backlog |

### PT-000: Project Requirements & Product Definition

- **Epic:** E0 · **Requirements:** FR-001 to FR-023, NFR-001 to NFR-010, DA-001
- **User story:** As the engineer, I want agreed requirements and rules so that later work is scoped and testable.
- **Acceptance criteria**
  - The README, CLAUDE.md, requirements, business rules, glossary, backlog and roadmap exist.
  - All functional, non-functional and business rule IDs are documented.
  - Internal links resolve.
  - No application code or dependencies are added.
  - A human has reviewed and accepted the documents.

### PT-001: Technical Architecture & Technology Selection

- **Epic:** E0 · **Requirements:** NFR-001, NFR-003, NFR-005, NFR-008, NFR-009; informs all FRs
- **User story:** As the engineer, I want recorded architecture decisions so that implementation is consistent.
- **Acceptance criteria**
  - Decisions cover frontend structure, state management, API style, persistence, real-time transport and mapping library, with reasons.
  - Supported tool and framework versions are confirmed.
  - The approach to geofence calculation and time handling is stated.
  - The approach to backend read-only enforcement (DA-001) is stated.
  - No application code is produced.

### PT-002: GitHub Repository & Project Management Setup

- **Epic:** E0 · **Requirements:** NFR-008, NFR-010
- **User story:** As the engineer, I want a repository and issue board so that work is traceable.
- **Acceptance criteria**
  - A GitHub repository exists with a `main` branch.
  - A `.gitignore` excludes build output, local databases and secrets.
  - Backlog items are created as issues and tracked in GitHub Projects.
  - GitHub Flow, branch naming, Conventional Commits and a Pull Request template are in place.
  - The one-off `main` branch bootstrap exception is documented and carried out only with explicit authorisation.
  - Where the repository plan allows, `main` requires Pull Requests and blocks force-pushes.
  - `AGENTS.md` provides concise Codex review instructions, and Codex automatic code review is enabled for the repository. Its comments are advisory; a human still approves and merges.

### PT-003: Angular Application Initialisation

- **Epic:** E0 · **Requirements:** NFR-003, NFR-007
- **User story:** As the engineer, I want a baseline Angular app so that features can be built on it.
- **Acceptance criteria**
  - A standalone-component application with TypeScript strict mode builds and runs.
  - The default unit test passes.
  - Run, build and test commands are documented from verified output.
  - Delivered on a dedicated branch with local validation and a Pull Request, when the ticket prompt authorises it.

### PT-004: ASP.NET Core Web API Initialisation

- **Epic:** E0 · **Requirements:** NFR-003, NFR-007, NFR-009
- **User story:** As the engineer, I want a baseline Web API so that the frontend has a backend to integrate with.
- **Acceptance criteria**
  - A .NET 10 Web API solution with a test project builds and runs.
  - A health endpoint responds successfully and is covered by a test.
  - Structured logging is configured.
  - Run and test commands are documented from verified output.
  - Delivered on a dedicated branch with local validation and a Pull Request, when the ticket prompt authorises it.

### PT-005: Code Quality & Development Standards

- **Epic:** E0 · **Requirements:** NFR-003, NFR-006, NFR-007, NFR-008
- **User story:** As the engineer, I want automated standards so that quality stays consistent.
- **Acceptance criteria**
  - Formatting and linting run for both applications with one documented command each.
  - Test conventions and business rule traceability are documented.
  - A check for committed secrets is chosen.
  - Delivered on a dedicated branch with local validation and a Pull Request, when the ticket prompt authorises it.

### PT-006: GitHub Actions CI Pipeline

- **Epic:** E0 · **Requirements:** NFR-010, NFR-007
- **User story:** As the engineer, I want pull requests verified automatically so that broken changes are caught.
- **Acceptance criteria**
  - Every Pull Request restores dependencies.
  - The frontend is built, linted and tested.
  - The backend is built and tested.
  - Relevant integration tests run.
  - Results are reported as Pull Request status checks, and any failure fails the check.
  - The workflow performs no deployment.
  - The workflow exposes no secrets.

## Sprint 1 to Sprint 7

All items below have status **Backlog**. Existing issue IDs are unchanged; PT-030 to PT-035 were added by the PT-000 revision, so IDs do not indicate delivery order. Delivery of every item follows the [delivery workflow](sprint-roadmap.md#delivery-workflow).

| Epic | Issue | Sprint | Title | User story | Priority | Points | Dependencies | Acceptance criteria | Requirements | Status |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| E1 | PT-007 | 1 | Application shell, navigation and layout | As a user, I want consistent navigation so that I can move between areas. | High | 5 | PT-003 | Routes for main areas; responsive and keyboard accessible; not-found page | NFR-002, NFR-003, NFR-004, NFR-006 | Backlog |
| E2 | PT-008 | 2 | Domain data and simulated seed data | As a developer, I want realistic data so that features can be demonstrated. | High | 5 | PT-004 | SQLite stores core concepts; at least 500 animals; BR-001 to BR-005 enforced; telemetry times generated relative to seeding | FR-001, FR-005, FR-007; NFR-005 | Backlog |
| E2 | PT-009 | 2 | Dashboard operational KPIs | As a Farm Manager, I want headline counts so that I can assess the farm. | Must | 3 | PT-007, PT-008 | AC-001.1 to AC-001.4 (alert counts from seeded alerts until Sprint 6) | FR-001 | Backlog |
| E2 | PT-010 | 2 | Dashboard device health | As a Farm Operator, I want collar health counts so that I can spot failures. | Must | 3 | PT-009 | AC-002.1 to AC-002.4 | FR-002 | Backlog |
| E3 | PT-011 | 3 | Livestock list and querying | As a Farm Manager, I want to find animals quickly. | Must | 5 | PT-007, PT-008 | AC-005.1, AC-005.3, AC-006.1 to AC-006.5 | FR-005, FR-006 | Backlog |
| E3 | PT-012 | 3 | Livestock detail | As a Farm Manager, I want one animal's details in one place. | Must | 3 | PT-011 | AC-005.2 to AC-005.4 | FR-005 | Backlog |
| E3 | PT-013 | 3 | Collar device views | As a Farm Operator, I want to inspect collar health. | Must | 5 | PT-007, PT-008 | AC-007.1 to AC-007.4 | FR-007 | Backlog |
| E3 | PT-030 | 3 | Livestock registration and update | As a Farm Manager, I want to register and update animals. | Must | 5 | PT-012 | AC-019.1 to AC-019.4 | FR-019 | Backlog |
| E3 | PT-032 | 3 | Collar registration and update | As a Farm Manager, I want to maintain the collar inventory. | Must | 5 | PT-013 | AC-021.1 to AC-021.5 | FR-021 | Backlog |
| E3 | PT-033 | 3 | Collar assignment | As a Farm Manager, I want to assign and unassign collars. | Must | 5 | PT-030, PT-032 | AC-022.1 to AC-022.4 (AC-022.5 is verified in PT-016) | FR-022 | Backlog |
| E3 | PT-031 | 3 | Livestock archiving | As a Farm Manager, I want to archive departed animals. | Should | 3 | PT-030, PT-033 | AC-020.1 to AC-020.5, using seeded paddock assignments and alerts | FR-020 | Backlog |
| E3 | PT-034 | 3 | Collar assignment history | As a Farm Operator, I want to see who wore a collar and when. | Should | 3 | PT-033 | AC-023.1 to AC-023.5 | FR-023 | Backlog |
| E4 | PT-014 | 4 | Livestock map | As a Farm Operator, I want to see where animals are. | Must | 5 | PT-008, PT-012 | AC-003.1 to AC-003.4; archived animals not plotted | FR-003 | Backlog |
| E4 | PT-015 | 4 | Paddock boundary display | As a Farm Operator, I want boundaries on the map for context. | Must | 3 | PT-014 | AC-004.1 to AC-004.3 using seeded paddocks | FR-004 | Backlog |
| E4 | PT-016 | 4 | Telemetry simulator and ingestion | As a developer, I want simulated telemetry so that monitoring can be shown. | Must | 5 | PT-008 | AC-010.1 to AC-010.5, AC-022.5 | FR-010 | Backlog |
| E4 | PT-017 | 4 | Movement history | As a Farm Operator, I want to trace an animal's path. | Should | 5 | PT-014, PT-016 | AC-015.1 to AC-015.5 | FR-015 | Backlog |
| E5 | PT-018 | 5 | Paddock management | As a Farm Manager, I want to maintain paddocks. | Must | 8 | PT-015 | AC-008.1 to AC-008.6 (AC-008.6 is verified in PT-020) | FR-008 | Backlog |
| E5 | PT-019 | 5 | Paddock assignment | As a Farm Manager, I want to set where animals should be. | Must | 3 | PT-012, PT-018 | AC-009.1 to AC-009.5 (AC-009.5 is verified in PT-020) | FR-009 | Backlog |
| E6 | PT-020 | 6 | Boundary breach detection | As a Farm Operator, I want to know when animals stray. | Must | 5 | PT-016, PT-019 | AC-011.1 to AC-011.6, AC-008.6, AC-009.5 | FR-011 | Backlog |
| E6 | PT-021 | 6 | Low battery and offline detection | As a Farm Operator, I want device problems flagged. | Must | 3 | PT-016 | AC-012.1 to AC-012.4 | FR-012 | Backlog |
| E6 | PT-022 | 6 | Alert view and acknowledgement | As a Farm Operator, I want to claim alerts I am handling. | Must | 5 | PT-020, PT-021 | AC-013.1 to AC-013.5 | FR-013 | Backlog |
| E6 | PT-023 | 6 | Real-time updates | As a Farm Operator, I want views to update live. | Should | 5 | PT-016, PT-022 | AC-014.1 to AC-014.3 | FR-014 | Backlog |
| E6 | PT-024 | 6 | Configurable alert thresholds | As a Farm Manager, I want thresholds that suit my farm. | Should | 3 | PT-021 | AC-017.1 to AC-017.3 | FR-017 | Backlog |
| E7 | PT-025 | 7 | End-to-end and rule coverage | As the engineer, I want confidence in critical behaviour. | High | 5 | PT-022 | Playwright covers key journeys; rule-to-test mapping complete | NFR-007 | Backlog |
| E7 | PT-026 | 7 | Performance, responsive and accessibility verification | As a user, I want a fast and accessible application. | High | 5 | PT-022 | Targets measured and results recorded, including shortfalls | NFR-001, NFR-002, NFR-005, NFR-006 | Backlog |
| E7 | PT-035 | 7 | Read-only public demonstration mode | As the engineer, I want visitors unable to change data so that a public demonstration is safe. | High | 5 | PT-022, PT-024, PT-033 | AC-DA1.1 to AC-DA1.5 | DA-001 | Backlog |
| E7 | PT-027 | 7 | Delivery pipeline and demonstration deployment | As a reviewer, I want to see the application running. | Medium | 5 | PT-006, PT-025, PT-035 | Repeatable release process separate from CI; deploys only when authorised; no unauthenticated public deployment without DA-001; simulated data disclaimer visible | NFR-008, NFR-009, NFR-010 | Backlog |
| E8 | PT-028 | Unscheduled | CSV export | As a Farm Manager, I want to take data elsewhere. | Could | 3 | PT-011, PT-022 | AC-016.1 to AC-016.4 | FR-016 | Backlog |
| E8 | PT-029 | Unscheduled | Authentication and roles | As a System Administrator, I want controlled access. | Could | 8 | PT-001, PT-007 | AC-018.1 to AC-018.4 | FR-018 | Backlog |

The "Priority" column uses MoSCoW for items that deliver a functional requirement and High/Medium for enabling work.

## Requirement traceability

| Requirement | Issue | Requirement | Issue |
| --- | --- | --- | --- |
| FR-001 | PT-009 | FR-010 | PT-016 |
| FR-002 | PT-010 | FR-011 | PT-020 |
| FR-003 | PT-014 | FR-012 | PT-021 |
| FR-004 | PT-015 | FR-013 | PT-022 |
| FR-005 | PT-011, PT-012 | FR-014 | PT-023 |
| FR-006 | PT-011 | FR-015 | PT-017 |
| FR-007 | PT-013 | FR-016 | PT-028 |
| FR-008 | PT-018 | FR-017 | PT-024 |
| FR-009 | PT-019 | FR-018 | PT-029 |
| FR-019 | PT-030 | FR-022 | PT-033, PT-016 |
| FR-020 | PT-031 | FR-023 | PT-034 |
| FR-021 | PT-032 | DA-001 | PT-035 |
