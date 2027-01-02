# PastureTrack – Product Backlog

Related: [Product requirements](../product/product-requirements.md) · [Business rules](../product/business-rules.md) · [Sprint roadmap](sprint-roadmap.md) · [GitHub workflow](../engineering/github-workflow.md)

This is a traceability index. Status, priority, story points, sprint, dependencies and acceptance criteria are maintained in [GitHub Issues](https://github.com/AusBruce/PastureTrack/issues) and the [project board](https://github.com/users/AusBruce/projects/1). Where the epic or sprint below differs from GitHub, GitHub is correct.

The table that was imported into GitHub remains in Git history (commit `fb51fa5`).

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

## Tickets

IDs do not indicate delivery order; dependencies govern that.

| Ticket | Issue | Title | Epic | Sprint | Requirements |
| --- | --- | --- | --- | --- | --- |
| PT-000 | [#1](https://github.com/AusBruce/PastureTrack/issues/1) | Project Requirements & Product Definition | E0 | 0 | FR-001 to FR-023, NFR-001 to NFR-010, DA-001 |
| PT-001 | [#2](https://github.com/AusBruce/PastureTrack/issues/2) | Technical Architecture & Technology Selection | E0 | 0 | NFR-001, NFR-003, NFR-005, NFR-008, NFR-009; informs all FRs |
| PT-002 | [#3](https://github.com/AusBruce/PastureTrack/issues/3) | GitHub Repository & Project Management Setup | E0 | 0 | NFR-008, NFR-010 |
| PT-003 | [#4](https://github.com/AusBruce/PastureTrack/issues/4) | Angular Application Initialisation | E0 | 0 | NFR-003, NFR-007 |
| PT-004 | [#5](https://github.com/AusBruce/PastureTrack/issues/5) | ASP.NET Core Web API Initialisation | E0 | 0 | NFR-003, NFR-007, NFR-009 |
| PT-005 | [#6](https://github.com/AusBruce/PastureTrack/issues/6) | Code Quality & Development Standards | E0 | 0 | NFR-003, NFR-006, NFR-007, NFR-008 |
| PT-006 | [#7](https://github.com/AusBruce/PastureTrack/issues/7) | GitHub Actions CI Pipeline | E0 | 0 | NFR-010, NFR-007 |
| PT-007 | [#8](https://github.com/AusBruce/PastureTrack/issues/8) | Application shell, navigation and layout | E1 | 1 | NFR-002, NFR-003, NFR-004, NFR-006 |
| PT-008 | [#9](https://github.com/AusBruce/PastureTrack/issues/9) | Domain data and simulated seed data | E2 | 2 | FR-001, FR-005, FR-007; NFR-005 |
| PT-009 | [#10](https://github.com/AusBruce/PastureTrack/issues/10) | Dashboard operational KPIs | E2 | 2 | FR-001 |
| PT-010 | [#11](https://github.com/AusBruce/PastureTrack/issues/11) | Dashboard device health | E2 | 2 | FR-002 |
| PT-011 | [#12](https://github.com/AusBruce/PastureTrack/issues/12) | Livestock list and querying | E3 | 3 | FR-005, FR-006 |
| PT-012 | [#13](https://github.com/AusBruce/PastureTrack/issues/13) | Livestock detail | E3 | 3 | FR-005 |
| PT-013 | [#14](https://github.com/AusBruce/PastureTrack/issues/14) | Collar device views | E3 | 3 | FR-007 |
| PT-014 | [#15](https://github.com/AusBruce/PastureTrack/issues/15) | Livestock map | E4 | 4 | FR-003 |
| PT-015 | [#16](https://github.com/AusBruce/PastureTrack/issues/16) | Paddock boundary display | E4 | 4 | FR-004 |
| PT-016 | [#17](https://github.com/AusBruce/PastureTrack/issues/17) | Telemetry simulator and ingestion | E4 | 4 | FR-010 |
| PT-017 | [#18](https://github.com/AusBruce/PastureTrack/issues/18) | Movement history | E4 | 4 | FR-015 |
| PT-018 | [#19](https://github.com/AusBruce/PastureTrack/issues/19) | Paddock management | E5 | 5 | FR-008 |
| PT-019 | [#20](https://github.com/AusBruce/PastureTrack/issues/20) | Paddock assignment | E5 | 5 | FR-009 |
| PT-020 | [#21](https://github.com/AusBruce/PastureTrack/issues/21) | Boundary breach detection | E6 | 6 | FR-011 |
| PT-021 | [#22](https://github.com/AusBruce/PastureTrack/issues/22) | Low battery and offline detection | E6 | 6 | FR-012 |
| PT-022 | [#23](https://github.com/AusBruce/PastureTrack/issues/23) | Alert view and acknowledgement | E6 | 6 | FR-013 |
| PT-023 | [#24](https://github.com/AusBruce/PastureTrack/issues/24) | Real-time updates | E6 | 6 | FR-014 |
| PT-024 | [#25](https://github.com/AusBruce/PastureTrack/issues/25) | Configurable alert thresholds | E6 | 6 | FR-017 |
| PT-025 | [#26](https://github.com/AusBruce/PastureTrack/issues/26) | End-to-end and rule coverage | E7 | 7 | NFR-007 |
| PT-026 | [#27](https://github.com/AusBruce/PastureTrack/issues/27) | Performance, responsive and accessibility verification | E7 | 7 | NFR-001, NFR-002, NFR-005, NFR-006 |
| PT-027 | [#28](https://github.com/AusBruce/PastureTrack/issues/28) | Delivery pipeline and demonstration deployment | E7 | 7 | NFR-008, NFR-009, NFR-010 |
| PT-028 | [#29](https://github.com/AusBruce/PastureTrack/issues/29) | CSV export | E8 | Unscheduled | FR-016 |
| PT-029 | [#30](https://github.com/AusBruce/PastureTrack/issues/30) | Authentication and roles | E8 | Unscheduled | FR-018 |
| PT-030 | [#31](https://github.com/AusBruce/PastureTrack/issues/31) | Livestock registration and update | E3 | 3 | FR-019 |
| PT-031 | [#32](https://github.com/AusBruce/PastureTrack/issues/32) | Livestock archiving | E3 | 3 | FR-020 |
| PT-032 | [#33](https://github.com/AusBruce/PastureTrack/issues/33) | Collar registration and update | E3 | 3 | FR-021 |
| PT-033 | [#34](https://github.com/AusBruce/PastureTrack/issues/34) | Collar assignment | E3 | 3 | FR-022 |
| PT-034 | [#35](https://github.com/AusBruce/PastureTrack/issues/35) | Collar assignment history | E3 | 3 | FR-023 |
| PT-035 | [#36](https://github.com/AusBruce/PastureTrack/issues/36) | Read-only public demonstration mode | E7 | 7 | DA-001 |
| PT-036 | [#56](https://github.com/AusBruce/PastureTrack/issues/56) | Azure infrastructure with Bicep | E7 | 8 | NFR-008, NFR-010, DA-001 |
| PT-037 | [#57](https://github.com/AusBruce/PastureTrack/issues/57) | GitHub Actions deployment with OIDC | E7 | 8 | NFR-008, NFR-010 |
| PT-038 | [#58](https://github.com/AusBruce/PastureTrack/issues/58) | Telemetry retention and demonstration database lifecycle | E7 | 8 | FR-010 |
| PT-039 | [#59](https://github.com/AusBruce/PastureTrack/issues/59) | Deployment verification and smoke tests | E7 | 8 | NFR-009, NFR-010, DA-001 |
| PT-040 | [#60](https://github.com/AusBruce/PastureTrack/issues/60) | Public demonstration and release documentation | E7 | 8 | NFR-008 |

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
