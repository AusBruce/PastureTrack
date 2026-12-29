# ADR 0006: Leaflet with server-side geofencing

**Status:** Accepted · **Date:** 29 December 2026 · **Issue:** PT-001

## Context

Maps show animals and boundaries, and breaches must be detected even with no browser open (FR-003, FR-004, FR-008, FR-011).

## Options considered

- Leaflet, MapLibre or OpenLayers for display.
- Breach detection on the client, the server or both.

## Decision

Leaflet 1.9 for display. Detection on the server only, using NetTopologySuite with a rounding tolerance that keeps boundary points inside.

## Consequences

One authoritative result. Geometry is testable in Domain.

## Trade-offs

Raster tiles and a third-party tile provider. Planar calculation in degrees. Leaflet 2 is a later migration.

Detail: [Map and geofencing](../backend-architecture.md#map-and-geofencing)
