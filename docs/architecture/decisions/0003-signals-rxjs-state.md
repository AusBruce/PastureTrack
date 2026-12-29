# ADR 0003: Signals for state, RxJS for events over time

**Status:** Accepted · **Date:** 29 December 2026 · **Issue:** PT-001

## Context

The application combines derived view state, HTTP data and live events. Multiple sources of truth are the main risk.

## Options considered

- Signals only.
- RxJS only.
- NgRx or SignalStore.
- Signals for state with RxJS for asynchronous streams.

## Decision

Hold state in signals and resources; use RxJS for debouncing, event streams and command concurrency. No state management library.

## Consequences

Little boilerplate. Each fact has one writable source.

## Trade-offs

No store developer tools. Revisit if several features must write the same client state.

Detail: [Signals and RxJS](../frontend-architecture.md#signals-and-rxjs)
