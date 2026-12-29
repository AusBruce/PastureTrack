# ADR 0005: SignalR for live updates, REST as the source of truth

**Status:** Accepted · **Date:** 29 December 2026 · **Amended:** after architecture review · **Issue:** PT-001

## Context

Views should update without refresh and recover from disconnection (FR-014).

## Options considered

- HTTP polling: simplest, wasteful.
- Server-Sent Events: one-way, more manual reconnection.
- Native WebSockets: everything hand-built.
- SignalR.

## Decision

SignalR broadcasts position batches and change notices. Clients load and reload state over REST, and reconcile periodically so that unpublished or missed notifications are recovered while connected. A server-assigned `LiveRevision` orders live state and is committed atomically with the state it describes. A dataset ID tells clients when the data has been replaced, and a stored mark keeps a location stale until a current one arrives. No Outbox or broker.

## Consequences

Recovery is a re-read, with no event replay. The public hub accepts no client calls.

## Trade-offs

Extra requests from notices and reconciliation, and a short period of possibly old data after a lost event. One revision counter to maintain. Scaling out would need a backplane.

Detail: [Real-time monitoring](../backend-architecture.md#real-time-monitoring)
