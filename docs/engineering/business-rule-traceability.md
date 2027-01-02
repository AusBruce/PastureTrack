# PastureTrack – Business rule traceability (NFR-007)

Each [business rule](../product/business-rules.md), the boundary conditions it turns on and the tests whose assertions check them. Compiled for PT-025 by reading the assertions, not only the names.

Find every test of a rule with `git grep -n "BR-006" -- backend/tests frontend/src frontend/e2e`.

Test files are under `backend/tests/PastureTrack.Domain.Tests` (domain), `backend/tests/PastureTrack.Api.Tests` (API, real SQLite) and `frontend/e2e/journeys` (browser).

| Rule | Requirements | Boundary conditions checked |
| --- | --- | --- |
| BR-001 | FR-005, FR-006, FR-019, FR-020, FR-022 | Case and surrounding spaces; archived identifiers stay taken; lengths of 50 and 51; simultaneous registration |
| BR-002 | FR-007, FR-010, FR-021, FR-022 | Case and spaces; unknown identifier in telemetry; no device created |
| BR-003 | FR-005, FR-020, FR-022, FR-023 | Second collar refused; replacement ends and starts at one instant; concurrent commands |
| BR-004 | FR-007, FR-022, FR-023 | One wearer; a reading at and between changeovers; delayed readings |
| BR-005 | FR-005, FR-009, FR-020 | One open assignment; move ends and starts at one instant; concurrent moves |
| BR-006 | FR-002, FR-007, FR-012, FR-017 | 0, 19.9, 20, 20.1 and 100 percent; silent collar keeps its alert |
| BR-007 | FR-002, FR-007, FR-010, FR-012, FR-017 | 14:59, 15:00 and 15:01; never reported; delayed upload; configured threshold |
| BR-008 | FR-009, FR-011 | Stale, older, future and invalid readings; no paddock; redraw and reassignment; collar silent |
| BR-009 | FR-004, FR-008, FR-011 | Edges, corners, about 10 cm outside; concave paddock |
| BR-010 | FR-001, FR-011 to FR-014, FR-017 | Repeated and simultaneous readings; acknowledged still blocks; new episode after recovery |
| BR-011 | FR-008, FR-009 | Refused with the count; history does not block; retirement racing assignment |
| BR-012 | many | UTC stored; Sydney, Brisbane and Perth; the repeated and skipped daylight saving hours |
| BR-013 | FR-002, FR-003, FR-005, FR-007, FR-011, FR-012, FR-014, FR-015 | Five minutes exactly and one second over; no default coordinates; late uploads; collar changes |
| BR-014 | FR-001, FR-013 | Acknowledged stays active; first time kept; resolved without acknowledgement |

## Tests

| Rule | Domain | API | Browser |
| --- | --- | --- | --- |
| BR-001 | `BusinessRuleTests`: `Case_and_surrounding_spaces_do_not_distinguish_identifiers` | `LivestockCommandTests`: `AC019_2_RefusesAnIdentifierInUseWhateverItsCaseOrSpacing`, `AC019_2_OfSimultaneousRegistrationsOfOneIdentifierExactlyOneSucceeds`, `AC019_4_LengthLimitsApplyToTheTrimmedValue`; `PersistenceTests`: `An_archived_identifier_cannot_be_reused` | `livestock-management` |
| BR-002 | `BusinessRuleTests`: `Case_and_surrounding_spaces_do_not_distinguish_identifiers` | `DeviceCommandTests`: `AC021_2_RefusesAnIdentifierInUseAndSaysWhichCollarHasIt`, `AC021_2_OfSimultaneousRegistrationsOfOneIdentifierExactlyOneSucceeds`; `TelemetryTests`: `AC010_4_InvalidReadingsAreRefusedAndTheValidOnesInTheBatchStillStored` | `collars` |
| BR-003 | – (a database constraint) | `AssignmentCommandTests`: `AC022_2_AnAnimalThatHasACollarIsNotGivenAnotherWithoutAReplacement`, `AC022_2_OfTwoSimultaneousCommandsExactlyOneTakesEffect`, `AC022_3_ReplacesTheCollarAtOneInstantAsOneChange`; `PersistenceTests`: `An_animal_cannot_wear_two_collars_at_once` | `collars` |
| BR-004 | `BusinessRuleTests`: `A_reading_at_a_changeover_belongs_to_the_new_wearer`, `A_reading_between_two_wearers_belongs_to_neither` | `TelemetryTests`: `AC022_5_DelayedReadingsBelongToWhoeverWoreTheCollarWhenTheyWereRecorded`, `ReadingsRacingAssignmentChangesAreAttributedByRecordedTime`; `PersistenceTests`: `A_collar_cannot_be_on_two_animals_at_once` | `collars`, `farm-map` |
| BR-005 | – (a database constraint) | `PaddockAssignmentTests`: `AC009_1_And_2_MovesSeveralAnimalsAtOneInstantKeepingHistory`, `AC009_3_TwoMovesOfOneAnimalAtOnceLeaveOneOpenAssignment`; `PersistenceTests`: `An_animal_cannot_be_in_two_paddocks_but_a_paddock_holds_many` | `paddock-assignments` |
| BR-006 | `AlertRuleTests`: `BR006_low_is_below_the_threshold` | `DeviceAlertTests`: `AC012_1_a_battery_below_the_threshold_raises_an_alert`, `AC012_2_one_episode_while_low_resolved_by_recovery_and_a_new_one_after`; `BreachAlertTests`: `A_collar_that_falls_silent_keeps_its_breach_and_low_battery_alerts` | `alerts`, `simulator`, `thresholds` |
| BR-007 | `BusinessRuleTests`: `A_device_is_offline_only_after_more_than_fifteen_minutes`, `A_collar_that_never_reported_is_measured_from_its_assignment` | `DeviceAlertTests`: `AC012_3_silence_for_longer_than_the_threshold_is_offline`, `A7_a_collar_never_heard_from_is_measured_from_when_it_was_put_on`; `LivestockDetailTests`: `OfflineIsMoreThanTheThresholdAndMakesTheLocationStale` | `alerts` |
| BR-008 | `TelemetryRuleTests`: `A_recorded_time_may_lead_the_server_by_the_tolerance_and_no_more`; `AlertRuleTests`: `BR008_a_concave_paddock_is_judged_by_its_shape` | `BreachAlertTests`: `AC011_1_to_4_one_alert_per_episode_raised_outside_and_resolved_inside`, `AC011_5_a_stale_reading_changes_nothing`, `AC011_5_a_reading_older_than_the_one_held_changes_nothing`, `AC011_6_no_paddock_means_no_breach_and_unassigning_resolves_one`, `AC008_6_a_redrawn_boundary_is_applied_to_the_last_position_without_moving_anyone`, `AC009_5_reassignment_judges_the_animal_against_its_new_paddock` | `alerts`, `simulator` |
| BR-009 | `AlertRuleTests`: `BR009_a_point_on_the_boundary_is_inside` | `BreachAlertTests`: `AC011_1_to_4_one_alert_per_episode_raised_outside_and_resolved_inside` (a reading on the fence resolves) | – |
| BR-010 | `AlertRuleTests`: `BR010_a_condition_has_at_most_one_active_alert` | `BreachAlertTests`: `BR010_readings_delivered_at_once_open_one_alert`, `An_acknowledged_alert_is_still_active_and_blocks_a_second_one`; `PersistenceTests`: `Only_one_unresolved_alert_of_a_type_exists_for_a_subject` | `alerts` |
| BR-011 | – (needs the stored assignments) | `PaddockCommandTests`: `AC008_4_AnOccupiedPaddockIsNotRetiredAndSaysHowManyToMove`, `RetiringAgainstAssigningLeavesNoAnimalInARetiredPaddock` | `paddock-management` |
| BR-012 | `BusinessRuleTests`: `A_local_time_is_refused`; frontend `shared/farm-time.spec.ts` | `MovementTests`: `ARepeatedHourIsCoveredAndASkippedTimeMeansTheJump` | `farm-map` (browser in UTC, times shown in farm time) |
| BR-013 | `TelemetryRuleTests`: `A_position_is_current_up_to_exactly_the_threshold`, `A_late_upload_moves_the_marker_but_does_not_clear_the_stale_mark` | `MapTests`: `APositionIsCurrentForFiveMinutesAfterItWasRecordedOnEveryView`, `AfterItsCollarIsRemovedAnAnimalStaysWhereItWasLastSeenMarkedStale`; `DeviceTests`: `ADelayedUploadRestoresConnectivityWithoutCallingItsPositionCurrent` | `farm-map`, `alerts` |
| BR-014 | `BusinessRuleTests`: `Acknowledging_an_alert_does_not_resolve_it` | `AlertApiTests`: `AC013_3_4_acknowledging_records_the_time_once_and_resolves_nothing`, `Q19_a_resolved_alert_that_was_never_acknowledged_cannot_be` | `alerts` |

## Gaps and limits

- **BR-003, BR-005 and BR-011** have no separate domain test: each is enforced by a database constraint or a query inside the write transaction, so the API tests over real SQLite are where it can fail.
- **BR-007 across daylight saving** has no test of its own. Elapsed time is calculated from UTC values only, which `A_local_time_is_refused` protects.
- **BR-009** is not driven from the browser: a fence-exact reading cannot be produced through the interface.
- **BR-013 "not by colour alone"** is checked as a different marker shape and in words; it has not been checked with a colour-vision simulation.
- The five-minute freshness window (Q3) is the proposed value, and its tests change with it.
