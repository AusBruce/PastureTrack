# ADR 0009: A disposable demonstration on Azure Container Apps that scales to zero

**Status:** Accepted · **Date:** 2 January 2027 · **Issues:** PT-036 to PT-040

## Context

PastureTrack is a portfolio project with occasional visitors. It needs a public address at the lowest practical recurring cost. It does not need continuous availability, durable data or production monitoring. ADR 0004 keeps the database in one SQLite file, ADR 0005 has no SignalR backplane, and ADR 0008 makes anything outside Development read-only.

The earlier approach in [release.md](../../engineering/release.md) ruled out scale-to-zero because it stops monitoring. For a demonstration with simulated data, that cost is accepted.

## Options considered

- Azure App Service: a fixed monthly charge for a container plan that can run this.
- A virtual machine with a disk: durable, but charged continuously and to be patched.
- Container Apps with one replica always running: no cold start, charged continuously.
- Container Apps Consumption with 0 to 1 replicas.

## Decision

- One Container Apps app, Consumption profile, Australia East, 0.5 vCPU, 1 GiB, 0 to 1 replicas, single revision, HTTPS on the platform's own host name.
- The database is a file on the replica's own disk. A new replica creates, migrates and seeds a new one.
- Simulated telemetry is kept for a rolling 24 hours, and the newest reading of each collar and of each animal for as long as the database lives. This applies only where `Telemetry:RetentionHours` is set, which the demonstration does. Elsewhere nothing is deleted.
- The image is public on GitHub Container Registry and deployed by digest. GitHub Actions signs in to Azure with OIDC as a user-assigned identity.
- No log workspace, registry, database service, storage account, custom domain or keep-alive.

## Consequences

- Nothing runs, and nothing is charged for compute, while nobody is looking.
- The first request after an idle period waits for the replica to start and seed the farm.
- Movement history and alerts start again with every new replica.
- A page left open and visible holds a connection and keeps the replica running.
- Logs can be watched while they are written and are not kept.

## Trade-offs

Monitoring does not run while the app is at zero, so this design is unsuitable for a real farm. There is no rate limiting: one replica at most bounds the compute that traffic can cause, not the traffic itself.
