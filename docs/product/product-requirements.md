# PastureTrack – Product Requirements

| Item | Value |
| --- | --- |
| Issue | PT-000 |
| Status | Accepted by the Product Owner (PT-000) |
| Related | [Business rules](business-rules.md) · [Glossary](glossary.md) · [Backlog](../planning/product-backlog.md) · [Roadmap](../planning/sprint-roadmap.md) |

Everything in this document is **planned**. Nothing has been implemented.

## 1. Product vision

Give Australian livestock farm teams one clear view of where their animals are, whether their GPS collars are healthy and what needs attention next.

## 2. Business context

Livestock operations cover large areas where manual checks take time and problems, such as an animal outside its paddock or a collar that has stopped reporting, can go unnoticed. PastureTrack brings simulated location and device data together with paddock boundaries and alerts so that operators can find and triage issues from one place.

This is a portfolio project. All livestock and GPS telemetry data is simulated, and no physical hardware is controlled.

## 3. Target users

| User | Responsibilities | Scope |
| --- | --- | --- |
| Farm Manager | Manages livestock, paddocks, devices and operational alerts | MVP |
| Farm Operator | Monitors positions, investigates device issues, acknowledges alerts | MVP |
| System Administrator | Manages users, permissions and configuration | Future release |

Until FR-018 is delivered there is no sign-in, so the Farm Manager and Farm Operator roles describe usage, not enforced permissions. Visitors to a public demonstration have read-only access ([section 13](#13-deployment-and-access-requirements)).

## 4. User stories

| ID | User story | Requirements |
| --- | --- | --- |
| US-01 | As a Farm Manager, I want a dashboard of herd and device KPIs so that I can judge the state of the farm at a glance. | FR-001, FR-002 |
| US-02 | As a Farm Operator, I want to see livestock and paddocks on a map so that I can find animals quickly. | FR-003, FR-004 |
| US-03 | As a Farm Manager, I want to find and inspect livestock records so that I can check individual animals. | FR-005, FR-006 |
| US-04 | As a Farm Operator, I want to inspect collar health so that I can investigate faulty devices. | FR-007, FR-012 |
| US-05 | As a Farm Manager, I want to define paddocks and assign livestock so that the system knows where animals should be. | FR-008, FR-009 |
| US-06 | As a developer demonstrating the product, I want simulated telemetry so that behaviour can be shown without hardware. | FR-010, FR-014 |
| US-07 | As a Farm Operator, I want to be alerted to breaches and device problems and acknowledge them so that the team knows they are being handled. | FR-011, FR-012, FR-013 |
| US-08 | As a Farm Operator, I want to see where an animal has been so that I can investigate an incident. | FR-015 |
| US-09 | As a Farm Manager, I want to export reports so that I can share or analyse data elsewhere. | FR-016 |
| US-10 | As a Farm Manager, I want to adjust alert thresholds so that alerts suit my operation. | FR-017 |
| US-11 | As a System Administrator, I want role-based access so that only authorised users can change data. | FR-018 |
| US-12 | As a Farm Manager, I want to register and update livestock so that records reflect the herd. | FR-019 |
| US-13 | As a Farm Manager, I want to archive animals that have left so that current views stay accurate without losing history. | FR-020 |
| US-14 | As a Farm Manager, I want to register and update collars so that the device inventory is accurate. | FR-021 |
| US-15 | As a Farm Manager, I want to assign and unassign collars so that telemetry is attributed to the right animal. | FR-022 |
| US-16 | As a Farm Operator, I want to see past collar assignments so that I can investigate which animal wore a collar and when. | FR-023 |

## 5. Functional requirements

### 5.1 Priority summary (MoSCoW)

| Priority | Requirements |
| --- | --- |
| Must Have | FR-001 to FR-013, FR-019, FR-021, FR-022 |
| Should Have | FR-014, FR-015, FR-017, FR-020, FR-023 |
| Could Have | FR-016, FR-018 |
| Won't Have (this project) | See [Out of scope](#10-explicit-out-of-scope-items) |

### FR-001: Display livestock totals and operational KPIs

**Priority:** Must Have · **Business rules:** BR-010, BR-014
**Business value:** Shows the state of the operation without opening individual records.

**Acceptance criteria**

- AC-001.1: The dashboard shows total livestock, active alerts by type, and unacknowledged alerts.
- AC-001.2: Each count matches the underlying records for the same data snapshot.
- AC-001.3: An acknowledged but unresolved alert is counted as active and not as unacknowledged.
- AC-001.4: With no data, counts show zero with an explanatory empty state; a failed load shows an error with a retry action.

### FR-002: Display device connectivity and battery health

**Priority:** Must Have · **Business rules:** BR-006, BR-007, BR-013
**Business value:** Highlights collars that can no longer be trusted to report.

**Acceptance criteria**

- AC-002.1: The dashboard shows counts of online, offline and low battery devices.
- AC-002.2: A device at 19% counts as low battery; a device at 20% does not.
- AC-002.3: A device last heard from 15 minutes ago is online; one heard from more than 15 minutes ago is offline.
- AC-002.4: A device can be counted as both offline and low battery, based on its last reported level.

### FR-003: Display livestock GPS locations on an interactive map

**Priority:** Must Have · **Business rules:** BR-012, BR-013
**Business value:** Lets operators locate animals without searching paddock by paddock.

**Acceptance criteria**

- AC-003.1: Each animal with a known location appears as a marker; the map supports pan and zoom.
- AC-003.2: Selecting a marker shows the animal identifier, last reading time in local time and a link to its details.
- AC-003.3: Stale locations are identified by text or shape as well as colour.
- AC-003.4: Animals with no location are not plotted, and the number not shown is stated.

### FR-004: Display virtual paddock boundaries

**Priority:** Must Have · **Business rules:** BR-009
**Business value:** Gives location data its operational meaning.

**Acceptance criteria**

- AC-004.1: Each paddock is drawn as a labelled polygon matching its stored vertices.
- AC-004.2: Selecting a paddock shows its name and number of assigned animals.
- AC-004.3: With no paddocks defined, the map still loads and states that none exist.

### FR-005: View livestock records and individual details

**Priority:** Must Have · **Business rules:** BR-001, BR-003, BR-005, BR-012, BR-013
**Business value:** Provides a single reference for each animal.

**Acceptance criteria**

- AC-005.1: The list shows identifier, type, assigned paddock and collar status.
- AC-005.2: The detail view shows the record, active collar, active paddock, last location with reading time and active alerts.
- AC-005.3: Missing collar, paddock or location values are shown as such, not left blank.
- AC-005.4: Requesting an unknown animal shows a "not found" state with a route back to the list.

### FR-006: Search, filter, sort and paginate livestock records

**Priority:** Must Have · **Business rules:** BR-001
**Business value:** Keeps large herds workable.

**Acceptance criteria**

- AC-006.1: Users can search by identifier or name, case-insensitively.
- AC-006.2: Users can filter by paddock, type, collar status and alert state, and combine filters with search.
- AC-006.3: Users can sort by identifier, name and paddock in either direction.
- AC-006.4: Results are paginated, and changing search or filters returns to the first page.
- AC-006.5: A search with no matches shows an empty state with a way to clear filters.

### FR-007: View GPS collar devices and health information

**Priority:** Must Have · **Business rules:** BR-002, BR-004, BR-006, BR-007, BR-012, BR-013
**Business value:** Supports investigation and maintenance of collars.

**Acceptance criteria**

- AC-007.1: The device list shows device identifier, assigned animal, battery level, connectivity and last telemetry time.
- AC-007.2: Unassigned devices are clearly identified.
- AC-007.3: A device that has never reported is shown as "awaiting first signal" with no invented battery level.
- AC-007.4: The device detail shows the last known location and marks it stale when the device is offline.

### FR-008: Create, read, update and delete virtual paddocks

**Priority:** Must Have · **Business rules:** BR-009, BR-011
**Business value:** Lets the farm adapt grazing areas as rotation changes.

**Acceptance criteria**

- AC-008.1: A paddock requires a unique name and a polygon of at least three distinct vertices with valid coordinates.
- AC-008.2: Self-intersecting or zero-area boundaries are rejected with a specific message.
- AC-008.3: Both client and server reject invalid input.
- AC-008.4: Deleting a paddock with active assignments is refused and states how many animals must be moved.
- AC-008.5: Deleting an unused paddock asks for confirmation, then removes it from lists and the map.
- AC-008.6: After a boundary is changed, assigned animals are re-evaluated against the new boundary (BR-008).

### FR-009: Assign livestock to paddocks

**Priority:** Must Have · **Business rules:** BR-005, BR-008, BR-011, BR-012
**Business value:** Defines where each animal is expected to be.

**Acceptance criteria**

- AC-009.1: One or more animals can be assigned to a paddock.
- AC-009.2: Assigning an already assigned animal ends the previous assignment and starts the new one as a single operation.
- AC-009.3: An animal never has two active paddock assignments, including under concurrent requests.
- AC-009.4: An animal can be unassigned.
- AC-009.5: After reassignment or unassignment, breach status is re-evaluated.

### FR-010: Simulate GPS telemetry updates

**Priority:** Must Have · **Business rules:** BR-002, BR-007, BR-012
**Business value:** Makes monitoring behaviour demonstrable and testable without hardware.

**Acceptance criteria**

- AC-010.1: The simulator produces device identifier, coordinates, battery level and recorded time (UTC).
- AC-010.2: It can be started and stopped, and runs at a configurable interval.
- AC-010.3: It can produce, on demand, a boundary breach, a low battery and an offline device.
- AC-010.4: Invalid or unknown-device telemetry is rejected and logged.
- AC-010.5: Simulated data is identified as simulated in the application.

### FR-011: Automatically detect paddock boundary breaches

**Priority:** Must Have · **Business rules:** BR-008, BR-009, BR-010, BR-013
**Business value:** Surfaces straying animals without manual map watching.

**Acceptance criteria**

- AC-011.1: A valid, current point outside the assigned paddock raises one boundary breach alert.
- AC-011.2: A point inside or exactly on the boundary raises none.
- AC-011.3: Further outside points do not create additional active alerts.
- AC-011.4: Returning inside resolves the alert; a later exit raises a new one.
- AC-011.5: Invalid, stale or out-of-order points neither raise nor resolve a breach alert.
- AC-011.6: An animal with no paddock assignment raises no breach alert.

### FR-012: Detect low battery and offline devices

**Priority:** Must Have · **Business rules:** BR-006, BR-007, BR-010, BR-013
**Business value:** Prompts maintenance before or when monitoring is lost.

**Acceptance criteria**

- AC-012.1: A reading below 20% raises one low battery alert; a reading of 20% or more resolves it.
- AC-012.2: Silence for more than 15 minutes raises one offline alert, even though no new telemetry triggers the check.
- AC-012.3: New telemetry resolves the offline alert.
- AC-012.4: Repeated evaluations of the same condition create no duplicate active alerts.

### FR-013: View and acknowledge operational alerts

**Priority:** Must Have · **Business rules:** BR-010, BR-012, BR-014
**Business value:** Coordinates the response and records that someone has seen the problem.

**Acceptance criteria**

- AC-013.1: Alerts show type, subject, raised time, status and, where applicable, acknowledged and resolved times.
- AC-013.2: Alerts can be filtered by type and status.
- AC-013.3: Acknowledging records the time and does not resolve the alert.
- AC-013.4: Acknowledging an already acknowledged alert does not change the original acknowledgement.
- AC-013.5: Resolved alerts remain viewable.

### FR-014: Receive real-time telemetry updates

**Priority:** Should Have · **Business rules:** BR-010, BR-013
**Business value:** Keeps views current without manual refresh.

**Acceptance criteria**

- AC-014.1: Open map, dashboard and alert views update without a manual refresh after the server accepts telemetry. No latency or update frequency target is approved (Q9).
- AC-014.2: Loss of the live connection is visibly indicated.
- AC-014.3: On reconnection, the client reloads current state so that missed updates are not lost.

### FR-015: View historical livestock movement

**Priority:** Should Have · **Business rules:** BR-012, BR-013
**Business value:** Supports incident investigation and grazing review.

**Acceptance criteria**

- AC-015.1: A user can select an animal and a date range and see its path in time order.
- AC-015.2: The date range is interpreted in local time and queried in UTC.
- AC-015.3: Gaps in telemetry are not drawn as continuous movement. A gap is proposed as more than 10 minutes, for confirmation (Q3).
- AC-015.4: A range with no data shows an empty state.
- AC-015.5: History follows the animal across collar replacements.

### FR-016: Export CSV reports

**Priority:** Could Have · **Business rules:** BR-012
**Business value:** Allows sharing and analysis outside the application.

**Acceptance criteria**

- AC-016.1: Livestock and alert data can be exported using the current filters, across all pages.
- AC-016.2: Files have a header row and correctly escape commas, quotes and line breaks.
- AC-016.3: Values that a spreadsheet could execute as formulas are neutralised.
- AC-016.4: Timestamps include their UTC offset.

### FR-017: Configure operational alert thresholds

**Priority:** Should Have · **Business rules:** BR-006, BR-007, BR-010
**Business value:** Adapts alerting to different collars and farm practices.

**Acceptance criteria**

- AC-017.1: The low battery percentage and offline duration can be changed; the defaults are 20% and 15 minutes.
- AC-017.2: Out-of-range values are rejected on client and server (proposed ranges: battery 1–99%, duration 1–1,440 minutes).
- AC-017.3: A saved change applies at the next evaluation without creating duplicate alerts.

### FR-018: Authenticate users and enforce role-based permissions

**Priority:** Could Have · **Business rules:** none directly
**Business value:** Protects farm data and limits who can change it.

**Acceptance criteria**

- AC-018.1: Unauthenticated requests to protected data are rejected.
- AC-018.2: Permissions are enforced by the server, not only hidden in the interface.
- AC-018.3: A documented role-permission matrix covers all three user roles.
- AC-018.4: Passwords and secrets are never stored in plain text or committed to source control.

### FR-019: Register and update livestock records

**Priority:** Must Have · **Business rules:** BR-001, BR-012
**Description:** A Farm Manager adds new animals and corrects or updates their details.
**Business value:** Keeps the herd register accurate as animals arrive and details change.
**User story:** US-12

**Acceptance criteria**

- AC-019.1: An animal can be registered with a unique identifier, a type and an optional name.
- AC-019.2: A duplicate identifier is rejected, ignoring case and surrounding spaces, including under concurrent requests.
- AC-019.3: Name and type can be updated. The identifier cannot be changed after registration.
- AC-019.4: Invalid input is rejected by both client and server with field-level messages.

**Edge cases**

- The identifier of an archived animal cannot be registered again.
- An archived animal cannot be edited (decided in PT-030).
- A new animal has no collar, paddock or location, and is shown as such.

### FR-020: Archive livestock records while preserving historical information

**Priority:** Should Have · **Business rules:** BR-001, BR-003, BR-005, BR-012
**Description:** A Farm Manager retires an animal that is no longer managed, without erasing its records.
**Business value:** Removes departed animals from daily operations while keeping an audit trail.
**User story:** US-13

**Acceptance criteria**

- AC-020.1: Archiving requires confirmation and records the time.
- AC-020.2: Archived animals are excluded from current totals, default lists and the map.
- AC-020.3: The record, assignment history, movement history and past alerts remain viewable.
- AC-020.4: Archiving ends any active collar and paddock assignments as part of the same operation (proposed, Q10).
- AC-020.5: An archived animal cannot be given a new collar or paddock assignment.

**Edge cases**

- Active alerts about the archived animal are resolved because it is no longer monitored; low battery and offline alerts remain with the collar (proposed, Q10).
- Archiving an already archived animal changes nothing.
- Restoring an archived animal is not a requirement (Q11).

### FR-021: Register and update GPS collar devices

**Priority:** Must Have · **Business rules:** BR-002, BR-012
**Description:** A Farm Manager adds collars to the inventory and updates their descriptive details.
**Business value:** Telemetry can only be trusted when it comes from a known device.
**User story:** US-14

**Acceptance criteria**

- AC-021.1: A collar can be registered with a unique device identifier and an optional label.
- AC-021.2: A duplicate device identifier is rejected, ignoring case and surrounding spaces, including under concurrent requests.
- AC-021.3: The label can be updated. The device identifier cannot be changed after registration.
- AC-021.4: Battery level, connectivity and location come only from telemetry and cannot be edited.
- AC-021.5: Invalid input is rejected by both client and server.

**Edge cases**

- A newly registered, unassigned collar is "awaiting first signal".
- Retiring or removing a collar is not a requirement (Q12).

### FR-022: Assign and unassign GPS collars to livestock

**Priority:** Must Have · **Business rules:** BR-001, BR-002, BR-003, BR-004, BR-012
**Description:** A Farm Manager links a collar to an animal, replaces it or removes it.
**Business value:** Determines which animal each location belongs to.
**User story:** US-15

**Acceptance criteria**

- AC-022.1: An unassigned collar can be assigned to an active animal that has no collar.
- AC-022.2: Assigning is rejected if the animal or the collar already has an active assignment, including under concurrent requests.
- AC-022.3: An explicit replace action ends the old assignment and starts the new one as one operation.
- AC-022.4: Unassigning records the end time and keeps the assignment in history.
- AC-022.5: Telemetry is attributed to the animal assigned at the reading's recorded time.

**Edge cases**

- Archived animals cannot be assigned a collar.
- Moving a collar between animals requires ending the first assignment; late telemetry stays with the earlier animal.
- After its collar is removed, an animal shows its own last reading, marked stale (Q13).

### FR-023: View historical GPS collar assignments

**Priority:** Should Have · **Business rules:** BR-003, BR-004, BR-012
**Description:** Users review which collar was on which animal, and when.
**Business value:** Explains movement history and supports investigation of device faults.
**User story:** US-16

**Acceptance criteria**

- AC-023.1: History is viewable from both the animal and the collar.
- AC-023.2: Each entry shows the other party, start time and end time, or that it is current, newest first.
- AC-023.3: Times are shown in the farm's local timezone.
- AC-023.4: History cannot be edited or deleted by users.
- AC-023.5: No history shows an empty state.

**Edge cases**

- History remains visible for archived animals.
- Reassigning the same collar to the same animal later creates a separate entry.
- Periods for one animal, or one collar, never overlap.

## 6. Non-functional requirements

These are engineering targets to be verified. None has been achieved or measured.

| ID | Requirement | Measurable target | Verification |
| --- | --- | --- | --- |
| NFR-001 | Fast initial dashboard load | KPIs rendered in under 2 seconds (median of 5 cold-cache loads). Environment: production build, local API already running, 500 seeded animals, current desktop Chrome, no throttling, on a developer laptop whose specification is recorded with results. | Timed browser measurement |
| NFR-002 | Responsive layouts | Core tasks usable without page-level horizontal scrolling at 360 px, 768 px and 1280 px widths. | Playwright and manual checks |
| NFR-003 | Modular architecture | Features separated; presentation, business logic and data access separated; business rules testable without a UI or database; no circular dependencies between features. | Code review and automated dependency check (tool chosen in PT-005) |
| NFR-004 | Meaningful UI states | Every data view has loading, error, empty and retry or recovery behaviour. | Component tests and review checklist |
| NFR-005 | Volume support | Functions correctly with at least 500 simulated animals and collars; list search and filter respond within 500 ms locally. | Seeded test run |
| NFR-006 | Accessibility | WCAG 2.2 AA for core tasks; no serious or critical automated violations; keyboard operation, including a non-map alternative for location and boundary tasks. | Automated scan plus manual keyboard and screen reader checks |
| NFR-007 | Automated tests for critical rules | Every business rule with runtime behaviour has automated tests, including its boundary values. | Test suite and rule-to-test mapping |
| NFR-008 | Input validation and secret hygiene | All write operations validated on client and server; no secrets or environment-specific sensitive configuration in Git. | API tests, review and secret scan |
| NFR-009 | Logging and diagnosis | Structured server logs with level, UTC timestamp and correlation ID; errors traceable from response to log; no secrets logged. | Integration tests and log review |
| NFR-010 | CI for pull requests | Every pull request is built and tested automatically; failures are visible and block merging where the repository plan allows. | GitHub Actions configuration (PT-006) |

## 7. MVP scope

The MVP is all Must Have requirements (FR-001 to FR-013, FR-019, FR-021 and FR-022) for a **single farm**, using seeded and simulated data, meeting the non-functional targets that apply to those features. Users can add to the seeded livestock and collar records and manage collar assignments.

Read-only enforcement (DA-001) is not part of the MVP feature set, but is required before any unauthenticated public deployment.

## 8. Future enhancements

| Enhancement | Notes |
| --- | --- |
| Real-time updates, movement history, configurable thresholds | FR-014, FR-015, FR-017 (Should Have) |
| Livestock archiving, collar assignment history | FR-020, FR-023 (Should Have) |
| CSV export, authentication and roles | FR-016, FR-018 (Could Have) |
| System Administrator features | Depends on FR-018 |
| Multiple farms | Farm exists as a domain concept from the start |
| Azure deployment | Sprint 8; public access requires DA-001 |

## 9. Assumptions

| ID | Assumption |
| --- | --- |
| A1 | One farm, with one configured IANA timezone (for example `Australia/Sydney`), used to display times. |
| A2 | Paddocks are simple polygons without holes, using WGS 84 latitude and longitude. |
| A3 | An alert is "active" until resolved, whether or not it has been acknowledged. |
| A4 | Alerts resolve automatically when the condition clears. There is no manual resolution. |
| A5 | The 20% and 15 minute values in BR-006 and BR-007 are defaults that FR-017 may later change. |
| A6 | Offline status is measured from the time the server last received telemetry; location currency uses the time the collar recorded it. |
| A7 | A newly assigned device that has never reported is measured from its assignment time. |
| A8 | English only, metric units. |

## 10. Explicit out-of-scope items

- Control of physical hardware, including virtual fencing stimuli or gates
- Integration with real GPS collars or vendor platforms
- Real livestock, farm or personal data
- Integration with NLIS or other regulatory systems
- Health, breeding, weight, feed or financial management
- Native mobile applications and offline-first operation
- SMS, email or push notifications
- Predictive analytics or machine learning
- Multi-tenant billing and subscriptions

## 11. Open questions

Question IDs are stable. Resolved questions are listed below and their IDs are not reused.

| ID | Question | Current position | Needed by |
| --- | --- | --- | --- |
| Q2 | How should GPS accuracy be treated near a boundary? | Working decision in Sprint 6, for confirmation: BR-008 and BR-009 apply as written, with only a rounding tolerance and no consecutive-sample rule, debounce or added delay. | Sprint 6 |
| Q3 | How recent must a location be to count as "current" (BR-008), and what counts as a gap in history? | Proposed in Sprint 4, for confirmation: current within 5 minutes of recording; a gap after more than 10 minutes. Both configurable. | Sprint 4 |
| Q4 | Should low battery need a recovery margin before resolving? | Working decision in Sprint 6, for confirmation: no margin. | Sprint 6 |
| Q5 | May paddocks overlap? | Proposed: yes; each animal is evaluated only against its own paddock. | Sprint 5 |
| Q6 | How long is telemetry history kept? | Nothing is deleted by default (proposed in Sprint 4). The public demonstration keeps a rolling 24 hours and the newest reading of each collar and animal, as approved for Sprint 8. | Sprint 4 |
| Q8 | How are deleted paddocks with past assignments treated? | Proposed: retired (hidden) rather than erased. | Sprint 5 |
| Q9 | How often is telemetry sent, and how quickly must views update? | Proposed in Sprint 4, for confirmation: the simulator reports every 30 seconds (5 to 600) and an open map re-reads every 10 seconds. | Sprint 4 |
| Q10 | Should archiving end active assignments and resolve animal alerts, or be refused until assignments are removed? | Proposed: end and resolve in one operation. Implemented as proposed in PT-031, for review. | Sprint 3 |
| Q11 | Can an archived animal be restored? | Not included. | Sprint 3 |
| Q12 | How is a faulty or lost collar retired? | Not included; it can be unassigned. | Sprint 3 |
| Q14 | May public visitors export CSV (FR-016)? | Undecided. | When FR-016 is scheduled |
| Q16 | Do unassigned collars raise low battery and offline alerts? | Working decision in Sprint 6, for confirmation: a collar that has reported is watched whether or not it is assigned. | PT-021 |
| Q18 | How should an offline device be produced on demand (AC-010.3), given the offline threshold? | Proposed in Sprint 4, for confirmation: the simulator silences a chosen collar, shown as pending until the usual threshold passes. | PT-016 |
| Q19 | Can a resolved alert still be acknowledged? | Working decision in Sprint 6, for confirmation: a resolved alert cannot be acknowledged for the first time. | PT-022 |

### Resolved by the Product Owner

| Earlier ID | Decision |
| --- | --- |
| Q1 | FR-019 to FR-023 added and scheduled for Sprint 3. |
| Q7 | The public demonstration is read-only, enforced by the backend ([section 13](#13-deployment-and-access-requirements)). |
| Q15 | Livestock types are a fixed list: Cattle and Sheep (PT-008). |
| Q13 | After a collar is removed or replaced, the detail view shows the newest reading attributed to that animal, marked stale with its time (PT-012). What happens to an active breach alert is not decided by this. |
| Q17 | The dashboard counts a collar that has never reported as awaiting first signal, neither online nor offline. An assigned one becomes offline once assigned for longer than the offline threshold (A7). Its battery is unknown (PT-010). The device views follow the same rule: such a collar shows as offline, saying that no first signal has arrived, so AC-007.3 applies to unassigned collars and those within the threshold (PT-013). |

## 12. Domain concepts

| Concept | Business meaning |
| --- | --- |
| Farm | The property whose operations are being managed. |
| Paddock | A named area of the farm with a virtual boundary. |
| Livestock | An individual animal being tracked. |
| Device | A GPS collar that reports location and health. |
| DeviceAssignment | The record that a particular collar is, or was, on a particular animal for a period. |
| PaddockAssignment | The record that an animal is, or was, expected to be in a particular paddock for a period. |
| Telemetry | A report from a collar: where it was, its battery level and when. |
| Alert | A record of an abnormal condition, from when it was raised until it was resolved. |

This is not a database design. The data model and architecture are decided in later issues.

## 13. Deployment and access requirements

Approved by the Product Owner. None of this is implemented.

### DA-001: Read-only public demonstration

| Environment | Access |
| --- | --- |
| Local development | Normal application functionality using simulated data |
| Public portfolio demonstration | Read-only for all visitors |

Public visitors may view dashboards, livestock, device information, maps and operational alerts. They must not create, modify, delete, archive, assign, unassign or acknowledge operational data.

**Acceptance criteria**

- AC-DA1.1: The backend rejects every request from a public visitor that would change operational data, whatever the client does.
- AC-DA1.2: The frontend does not offer change actions in read-only mode and states that the demonstration is read-only.
- AC-DA1.3: Automated tests show that each change operation is refused in read-only mode.
- AC-DA1.4: Internal simulated telemetry may continue to update data, including resulting alerts, independently of visitor permissions.
- AC-DA1.5: If read-only mode is not explicitly disabled, a deployed environment starts in read-only mode (proposed).

**Notes**

- DA-001 is a prerequisite for any unauthenticated public deployment.
- It does not depend on FR-018. Authentication and role-based access control remain Could Have.
- Proposed interpretation: controlling the simulator and changing thresholds also count as changes and are unavailable to visitors.
