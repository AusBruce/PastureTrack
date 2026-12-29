# AGENTS.md

PastureTrack is a livestock management portfolio application using simulated data only.

Read before reviewing:

- Requirements: `docs/product/product-requirements.md`
- Business rules: `docs/product/business-rules.md`
- Architecture: `docs/architecture/` (decisions in `docs/architecture/decisions/`)
- Working rules: `CLAUDE.md`

Review comments are advisory. A human approves and merges every Pull Request.

## Code Review Rules

### Behaviour

- Flag behaviour that contradicts a requirement or business rule (BR-nnn), including boundaries: battery exactly 20%, silence exactly 15 minutes, and a point on a paddock boundary.
- Flag business-critical changes without tests. Flag tests weakened to make a build pass.
- Open questions are not requirements. Flag code that silently decides one.

### Frontend

- Features must not import each other. State has one writable source; do not copy signals in an `effect`.
- Flag leaked subscriptions, nested subscriptions and reads that can overwrite newer data.

### Backend and data

- Flag incompatible API contract changes.
- Writes must use short transactions. Retry the whole transaction, only for SQLite lock contention.
- `LiveRevision` must change in the same transaction as the state it describes, and clients must not apply older state over newer.
- Breach detection belongs on the backend.

### Security

- `GET` must not change data. The SignalR hub must have no client-callable methods.
- Flag any external write that bypasses the read-only guard, and any committed secret.

Leave formatting and lint findings to CI.
