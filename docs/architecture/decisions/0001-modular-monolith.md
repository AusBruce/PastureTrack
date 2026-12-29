# ADR 0001: Modular monolith with vertical slices and a Domain project

**Status:** Accepted · **Date:** 29 December 2026 · **Issue:** PT-001

## Context

One engineer builds and runs the application. Business rules are shared by several features and must be testable without a UI or database (NFR-003, NFR-007).

## Options considered

- Traditional layers: familiar, but each change touches every layer.
- Clean Architecture: strong isolation, more projects and interfaces than needed.
- Vertical slices only: quick to deliver, but shared rules get duplicated.
- Microservices: no requirement justifies the operational cost.
- Vertical slices plus a Domain project.

## Decision

One deployable ASP.NET Core application, organised by feature, over a Domain project with no web or persistence dependencies. Minimal APIs; EF Core used directly.

## Consequences

Simple to run and follow. Single instance only.

## Trade-offs

Keeping rules in Domain relies on discipline and review. Controllers would also work.

Detail: [Application structure](../backend-architecture.md#application-structure)
