# PastureTrack – Business Rules

Related: [Product requirements](product-requirements.md) · [Glossary](glossary.md)

These rules are planned behaviour. BR-001 to BR-005 are enforced by the domain model and database (PT-008); BR-001 and BR-002 also apply to registration (PT-030, PT-032), and BR-003, BR-004 and BR-012 to collar assignment and history (PT-033, PT-034); archiving (PT-031) applies BR-001, BR-003, BR-005 and BR-012; BR-004 attribution of new readings comes with ingestion. BR-006 and BR-007 are applied to the dashboard's collar counts (PT-010), without alerts or scheduled detection; paddock editing and assignment (PT-018, PT-019) apply BR-005, BR-011 and BR-012 and hold boundaries to the shape BR-009 assumes; the others are not implemented. Edge-case decisions that go beyond a rule's wording are proposals for review; see the assumptions and open questions in the product requirements.

## Summary

| ID | Rule | Requirements |
| --- | --- | --- |
| BR-001 | Unique livestock identifier | FR-005, FR-006, FR-019, FR-020, FR-022 |
| BR-002 | Unique collar device identifier | FR-007, FR-010, FR-021, FR-022 |
| BR-003 | One active collar per animal | FR-005, FR-020, FR-022, FR-023 |
| BR-004 | One active animal per collar | FR-007, FR-022, FR-023 |
| BR-005 | One active paddock per animal | FR-005, FR-009, FR-020 |
| BR-006 | Low battery below 20% | FR-002, FR-007, FR-012, FR-017 |
| BR-007 | Offline after more than 15 minutes | FR-002, FR-007, FR-010, FR-012, FR-017 |
| BR-008 | Boundary breach alert | FR-009, FR-011 |
| BR-009 | On the boundary is inside | FR-004, FR-008, FR-011 |
| BR-010 | No duplicate active alerts | FR-001, FR-011, FR-012, FR-013, FR-014, FR-017 |
| BR-011 | Occupied paddocks cannot be deleted | FR-008, FR-009 |
| BR-012 | Store UTC, display local | FR-003, FR-005, FR-007, FR-009, FR-010, FR-013, FR-015, FR-016, FR-019, FR-020, FR-021, FR-022, FR-023 |
| BR-013 | Keep and mark stale locations | FR-002, FR-003, FR-005, FR-007, FR-011, FR-012, FR-014, FR-015 |
| BR-014 | Acknowledgement is not resolution | FR-001, FR-013 |

## Rules

### BR-001: Unique livestock identifier

**Rule:** Every livestock record must have a unique identifier.

**Rationale:** Alerts, assignments and history must refer to exactly one animal.

**Edge cases**
- Identifiers are compared ignoring case and surrounding spaces.
- Identifiers are not reused after an animal leaves the herd.
- Two animals may share a name; they may not share an identifier.

**Example:** `LV-0042` exists, so creating `lv-0042 ` is rejected.

### BR-002: Unique collar device identifier

**Rule:** Every GPS collar must have a unique device identifier.

**Rationale:** Telemetry is attributed to a collar by this identifier.

**Edge cases**
- Compared ignoring case and surrounding spaces.
- Telemetry from an unknown identifier is rejected and logged; no device is created automatically.

**Example:** A second registration of `COL-1001` is rejected.

### BR-003: One active collar per animal

**Rule:** A livestock animal may have at most one active collar assignment at any time.

**Rationale:** Two active collars could report conflicting locations.

**Edge cases**
- An animal may have no collar.
- Replacing a collar ends the old assignment before the new one begins, as one operation.
- Past assignments are retained.
- Concurrent assignment attempts must not both succeed.

**Example:** `LV-0042` wears `COL-1001`. Assigning `COL-1002` without ending the first is rejected.

### BR-004: One active animal per collar

**Rule:** A collar may have at most one active livestock assignment at any time.

**Rationale:** A reading must belong to one animal.

**Edge cases**
- A collar may be unassigned; its telemetry updates device health but no animal's location.
- Telemetry is attributed to the animal assigned at the reading's recorded time, so late data does not move to the new wearer.

**Example:** `COL-1001` moves from `LV-0042` to `LV-0077` at 02:00 UTC. A delayed reading recorded at 01:55 UTC still belongs to `LV-0042`.

### BR-005: One active paddock per animal

**Rule:** A livestock animal may have at most one active paddock assignment at any time.

**Rationale:** Breach detection needs a single expected area.

**Edge cases**
- An animal may be unassigned, in which case no breach is evaluated.
- Moving an animal ends the old assignment and starts the new one together.
- Overlapping paddock shapes do not create multiple assignments.

**Example:** Moving `LV-0042` from North to South leaves only South active.

### BR-006: Low battery threshold

**Rule:** A battery level below 20 percent triggers a low battery alert.

**Rationale:** Gives time to recharge or replace a collar before it stops reporting.

**Edge cases**
- The threshold is exclusive: 20% does not alert.
- A reading of 20% or more resolves an active alert.
- Values outside 0–100 are invalid and ignored for alerting.
- An offline device keeps its low battery alert, as there is no evidence it recovered.
- 20% is the default; FR-017 may make it configurable.

**Examples**

| Reading | Result |
| --- | --- |
| 25% | No alert |
| 20% | No alert |
| 19.9% | Alert raised |
| 18% after 19% | Existing alert remains; no new alert |
| 80% after recharge | Alert resolved |

### BR-007: Offline threshold

**Rule:** A device is considered offline when no telemetry has been received for more than 15 minutes.

**Rationale:** Tolerates short gaps while still exposing loss of monitoring.

**Edge cases**
- Exactly 15 minutes is not offline.
- Detection must run on a schedule, because silence produces no event.
- "Received" means accepted by the server. A delayed upload of old readings shows the device is communicating, but does not make its location current.
- A newly assigned device that has never reported is measured from its assignment time (assumption A7).
- If the simulator is stopped, devices will correctly become offline.
- 15 minutes is the default; FR-017 may make it configurable.

**Examples** (last received 01:00:00 UTC)

| Checked at | Status |
| --- | --- |
| 01:14:59 | Online |
| 01:15:00 | Online |
| 01:15:01 | Offline |

### BR-008: Boundary breach

**Rule:** A valid, current GPS location outside the assigned paddock triggers a boundary breach alert.

**Rationale:** Alerts should reflect where an animal is now, based on trustworthy data.

**Definitions (proposed)**
- **Valid:** latitude within −90 to 90, longitude within −180 to 180, from a known device with a recorded time that is not in the future beyond a small clock tolerance.
- **Current:** recorded within 5 minutes. This is the proposed, configurable demonstration value for open question Q3, not yet confirmed.

**Edge cases**
- No paddock assignment means no evaluation.
- Invalid, old or out-of-order points neither raise nor resolve alerts.
- A current point inside the paddock resolves the active alert.
- Reassignment or a boundary edit re-evaluates the last current point. Unassignment resolves the alert.
- A breaching animal whose collar goes offline keeps the breach alert.
- GPS drift near a fence line may cause repeated alerts (open question Q2).

**Example:** `LV-0042` is assigned to North but a current reading places it in South: one breach alert is raised.

### BR-009: Points on the boundary

**Rule:** A GPS point located exactly on a paddock boundary is considered inside the paddock.

**Rationale:** Avoids false alerts at the fence line and gives a deterministic result.

**Edge cases**
- Applies to edges and vertices.
- "Exactly" needs a documented numeric tolerance because of floating-point arithmetic; the value is set during design.

**Example:** For a square from (0, 0) to (10, 10) in illustrative coordinates, (10, 5) and (10, 10) are inside; (10.001, 5) is outside.

### BR-010: No duplicate active alerts

**Rule:** A continuous abnormal condition must not generate duplicate active alerts of the same type for the same subject.

**Rationale:** Repeated alerts hide new problems and erode trust.

**Edge cases**
- The subject is the animal for a boundary breach and the device for low battery and offline.
- Acknowledged alerts are still active, so they also block duplicates.
- Different types may be active together for one subject.
- Once resolved, a recurrence raises a new alert.
- Concurrent processing must not create duplicates.

**Example:** Ten consecutive outside readings produce one breach alert.

### BR-011: Deleting an occupied paddock

**Rule:** A paddock with active livestock assignments cannot be deleted directly.

**Rationale:** Prevents animals silently losing their expected location and breach monitoring.

**Edge cases**
- Animals must first be reassigned or unassigned.
- Only active assignments block deletion; historical ones do not, and history is preserved (open question Q8).
- An assignment made while deletion is in progress must not leave an orphan.

**Example:** Deleting North with 12 animals is refused with the count. After they are moved, deletion is allowed.

### BR-012: Timestamps

**Rule:** All timestamps must be stored in UTC and displayed in the appropriate local timezone.

**Rationale:** Australian states differ in offset and daylight saving practice.

**Edge cases**
- "Appropriate" means the farm's configured IANA timezone (assumption A1), not the viewer's device.
- Elapsed time is calculated in UTC, so daylight saving changes do not affect offline detection.
- Local times repeat when daylight saving ends, so the zone or offset is shown where ambiguity matters.

**Examples** (stored `2027-01-15T03:00:00Z`)

| Farm timezone | Displayed |
| --- | --- |
| `Australia/Sydney` | 15 January 2027, 2:00 pm AEDT |
| `Australia/Brisbane` | 15 January 2027, 1:00 pm AEST |
| `Australia/Perth` | 15 January 2027, 11:00 am AWST |

In Sydney, 2:30 am on 4 April 2027 occurs twice: `2027-04-03T15:30:00Z` (AEDT) and `2027-04-03T16:30:00Z` (AEST).

### BR-013: Stale locations

**Rule:** Offline devices retain their last known valid location, which must be identified as stale.

**Rationale:** The last position helps find the animal, but must not be mistaken for its current position.

**Edge cases**
- An invalid reading does not overwrite the last valid location.
- A device with no valid location has none to show; no default coordinates are used.
- The stale marking includes the reading time and does not rely on colour alone.
- Reconnection removes the marking only once a current valid location arrives.

**Example:** A collar silent for 2 hours appears on the map as "Stale – last seen 9:05 am AEDT".

### BR-014: Acknowledgement and resolution

**Rule:** Acknowledging an alert does not automatically resolve its underlying abnormal condition.

**Rationale:** "Someone has seen it" and "it is fixed" are different facts.

**Edge cases**
- An alert can resolve without ever being acknowledged; it remains in history.
- An acknowledged alert stays active until the condition clears.
- A resolved alert does not reopen; a recurrence is a new alert.

**Example**

| Time | Event | Alert status |
| --- | --- | --- |
| 09:00 | Animal leaves paddock | Open |
| 09:05 | Operator acknowledges | Acknowledged (still active) |
| 09:40 | Animal returns | Resolved |
