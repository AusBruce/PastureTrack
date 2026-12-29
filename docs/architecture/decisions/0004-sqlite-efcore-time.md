# ADR 0004: SQLite with EF Core and UTC timestamps

**Status:** Accepted · **Date:** 29 December 2026 · **Amended:** after architecture review · **Issue:** PT-001

## Context

The project must run from a clone with no server to install, enforce uniqueness rules and store UTC (BR-012).

## Options considered

- SQLite.
- PostgreSQL.
- SQL Server.

## Decision

SQLite with EF Core 10. UTC `DateTime`, partial unique indexes for active records and application-managed version tokens. Short write transactions; rule conflicts, version conflicts and temporary locking are handled separately, and only locking is retried, as a whole transaction with a bound.

## Consequences

No database server. Constraints enforce assignment and alert rules.

## Trade-offs

One writer at a time, no true asynchronous I/O (lock waits block a thread), no native row version, limited schema changes and fast telemetry growth. Regenerate migrations if the provider changes.

Detail: [Data model](../backend-architecture.md#data-model)
