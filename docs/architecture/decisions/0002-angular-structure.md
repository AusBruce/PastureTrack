# ADR 0002: Feature-based Angular 22 without zones

**Status:** Accepted · **Date:** 29 December 2026 · **Issue:** PT-001

## Context

The frontend needs clear feature boundaries and supported versions (NFR-001, NFR-003).

## Options considered

- Folders by technical type.
- Folders by feature.
- A monorepo tool such as Nx.

## Decision

Standalone, lazily loaded feature folders with shared `api/`, `core/`, `layout/` and `shared/`. Angular 22, zoneless and `OnPush`; TypeScript 6.0.

## Consequences

Features do not import each other. Template state must be held in signals.

## Trade-offs

API clients live outside their features. No workspace tooling.

Detail: [Frontend structure](../frontend-architecture.md#structure)
