# ADR 0007: Independent acknowledgement and resolution

**Status:** Accepted · **Date:** 29 December 2026 · **Amended:** after architecture review and in PT-020 · **Issue:** PT-001

## Context

Acknowledging an alert must not resolve it, and a continuous condition must not duplicate alerts (BR-010, BR-014).

## Options considered

- A single status field.
- An event log of alert changes.
- Separate acknowledged and resolved timestamps.

## Decision

Two nullable timestamps with derived status, evaluated in the same transaction as the triggering change and guarded by partial unique indexes.

## Consequences

Duplicates are prevented by the database. An alert may resolve without acknowledgement.

## Trade-offs

No full audit trail of changes. Ingestion does more work per batch. Active alerts are read under the write lock, so the planned single rerun after a unique violation was not needed.

Detail: [Alert processing](../backend-architecture.md#alert-processing)
