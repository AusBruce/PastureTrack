# PastureTrack – Frontend Architecture

Related: [Overview](architecture-overview.md) · [Backend](backend-architecture.md) · [Testing](testing-strategy.md)

Planned design. The application shell, routes and placeholder pages exist (PT-007), the dashboard loads its counts through `api/` (PT-009) and the livestock list keeps its query in the address (PT-011), the livestock detail view and its farm-time pipe exist (PT-012), the device list and detail views (PT-013), and livestock and device registration and editing with typed reactive forms (PT-030, PT-032), and the collar assignment pages (PT-033), the archive dialog (PT-031) and the assignment history pages (PT-034); the live connection, the error interceptor and the shared state panel do not. Folders are created when a ticket first needs them.

## Structure

```text
src/app/
├── core/        # singletons: config, error interceptor, live connection, farm time
├── layout/      # shell, navigation, read-only banner
├── api/         # one typed client and DTO file per REST resource
├── shared/      # reused UI only: state panel, status badge, map, pipes, validators
└── features/
    ├── dashboard/
    ├── livestock/
    ├── devices/
    ├── map/
    ├── paddocks/
    └── alerts/
```

Import direction is `features → api, shared, core`. **Features never import each other**, which is why API clients sit in `api/` and Leaflet code used by both `map` and `paddocks` sits in `shared/`. dependency-cruiser enforces this (NFR-003); see [code quality](../engineering/code-quality.md).

No facades, base components, barrel files or generic CRUD services.

## Conventions

| Topic | Decision |
| --- | --- |
| Components | Standalone. Page components load data and issue commands; child components use `input()` and `output()`. Split a component when it is doing two jobs, not by rule |
| Routing | Lazy `loadChildren` or `loadComponent` per feature; Leaflet loads only with map routes |
| Dependency injection | API clients and the live connection are root singletons. Feature state is provided on the feature route, so it is discarded on leaving |
| Communication | Parent and child by inputs and outputs; siblings through feature state; shareable list state in the URL |
| Change detection | Zoneless and `OnPush`, the Angular 22 defaults. Do not add `zone.js`. State shown in templates is held in signals |
| Lifecycle | `takeUntilDestroyed` for manual subscriptions; map disposed through `DestroyRef` |
| HTTP | One functional interceptor maps failures to a typed `AppError` with the trace ID. No global retry or spinner |
| UI states | A shared state panel for loading, empty, error and retry (NFR-004) |
| Responsive | Material and CDK breakpoints; tables become lists at 360 px (NFR-002) |
| Accessibility | The map is never the only route: a list of locations and a coordinate form for boundaries. Manage focus on navigation; use live regions sparingly (NFR-006) |
| Time | One pipe formats UTC in the **farm** timezone with its abbreviation (BR-012) |
| Forms | Typed Reactive Forms. Signal Forms are deferred |
| Tests | Beside the source file |

## Signals and RxJS

**Signals answer "what is the value now?"; RxJS answers "what happens over time?". Each fact has one writable source.**

| Scenario | Pattern | Reason |
| --- | --- | --- |
| Panel open, selected marker | `signal()` | Local and synchronous |
| KPI percentages, filtered marker set | `computed()` | Derived, never stored |
| Drawing Leaflet markers from state | `effect()` | A side effect on a non-Angular library |
| Dashboard and detail reads | `httpResource` | Value, status and error; cancels superseded reads |
| Livestock search box | `valueChanges` → `debounceTime`, `distinctUntilChanged` → URL query | Limits requests while typing |
| Livestock list | URL query → `toSignal()` → `rxResource` | The URL is the only source of filter state |
| Create, update, assign | `HttpClient` Observable; button disabled while pending | One-off command, then reload the affected resource |
| Acknowledge | `exhaustMap` | Ignores double clicks |
| Forms | Reactive Forms with cross-field validators | `toSignal(valueChanges)` only when needed for display |
| Incoming hub events | Private `Subject` exposed as `Observable` | Discrete events with no current value |
| Connection state | `signal()` | Current value read by the banner |
| Live positions | Feature `signal` holding a map, updated once per batch and merged by revision | One render per batch; older data never overwrites newer |
| Live alerts and KPIs | Event → coalesce → fetch → resource `set()` | The server stays authoritative |

`BehaviorSubject` is not planned, because signals cover current values. Use `AsyncPipe` only for a stream consumed solely by a template, and `toObservable()` only when a signal must feed a time-based pipeline.

| Operator | Use |
| --- | --- |
| `map`, `filter`, `debounceTime`, `distinctUntilChanged`, `takeUntilDestroyed` | As above |
| `switchMap` | Reload on reconnection; newest read wins |
| `exhaustMap` | Acknowledge and form submission |
| `concatMap` | Only if ordered saves become necessary |
| `catchError` | Inside the inner stream, so the outer stream survives |
| `retry` | Never on writes; reads offer a visible retry |
| `mergeMap`, `combineLatest`, `shareReplay` | Not planned: no parallel writes, `computed()` combines state and resources share results |

| Problem | Prevention |
| --- | --- |
| Nested subscriptions | Flattening operators; never `subscribe` inside `subscribe` |
| Memory leaks | `takeUntilDestroyed`; route-scoped state |
| Duplicate requests | One resource per feature state |
| Races and stale views | Cancelling reads; merge live positions by `LiveRevision`; periodic reconciliation and reload on reconnection |
| Needless effects and multiple truths | Never copy state in an `effect`; use `computed()` |

## Live connection

One service in `core/` owns the SignalR connection, its retry policy and the reconciliation triggers (timer, tab visible, reconnected). Features re-read their own resources in response, without a loading state (`core/live-refresh.ts`). See [reliability and reconciliation](backend-architecture.md#reliability-and-reconciliation) and [live state ordering](backend-architecture.md#live-state-ordering).

`reload()` on a resource does nothing while it is already loading, so a notice received during a load must be remembered and followed by one more reload.

## Map

Leaflet is touched only by `shared/map/map-canvas.ts`, which takes points, areas and tracks as inputs and changes only what differs. The map and movement history pages load it lazily; it is not in the initial bundle. The map polls with `timer`, paused while the tab is hidden, through `exhaustMap`. See [farm map](../engineering/map-api.md).

## State management library

NgRx and SignalStore are **not used**: state is mostly server data owned by one feature. Revisit if several features must write the same client-side state.
