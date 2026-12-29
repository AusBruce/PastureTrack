# ADR 0008: Fail-closed read-only guard

**Status:** Accepted · **Date:** 29 December 2026 · **Amended:** after architecture review · **Issue:** PT-001

## Context

An unauthenticated public demonstration must reject all changes on the backend (DA-001).

## Options considered

- Authorisation on each endpoint: easy to forget.
- One guard over all unsafe HTTP methods.
- A separate read-only build.

## Decision

One guard refuses every method except `GET`, `HEAD` and `OPTIONS` in read-only mode, exempting only three exact hub method and path pairs. Read-only is the default unless explicitly disabled (AC-DA1.5), and disabling it is accepted only in `Development`. This is the security policy for the initial release. Authenticated write access in production may be introduced only through a separate, approved architecture decision. WebSockets only, with no exemption, was considered and not chosen because it drops the fallback transports.

## Consequences

New endpoints are protected automatically. The in-process simulator is unaffected.

## Trade-offs

`GET` must never change data, and the hub must never accept client calls.

Detail: [Read-only enforcement](../architecture-overview.md#read-only-enforcement-da-001)
