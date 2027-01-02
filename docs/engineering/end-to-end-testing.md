# PastureTrack – End-to-end testing

Playwright journeys through the real application (PT-025): the Angular production build served by the Release API, with its SignalR hub, over a real SQLite database.

## Running

From the repository root, with Node 24 and the .NET 10 SDK:

```sh
cd frontend && npm ci && npx playwright install chromium && cd ..   # once
scripts/e2e.sh                                    # builds both, then runs everything
scripts/e2e.sh --no-build journeys/alerts         # one file, reusing the builds
cd frontend && npx playwright show-report         # after a run
```

A failed test keeps a trace, a screenshot and the server's log in the report.

## How tests are isolated

- Each test gets **its own seeded database** in a temporary directory and its own server on a free port, removed afterwards. The development database is never opened.
- Two workers run in parallel; nothing is shared between them. There are no retries: a test that fails once has failed.
- Intervals are shortened (offline check 5 s, reconciliation 10 s). Tests of the live connection lengthen reconciliation to ten minutes, so that only the hub or a reconnection can have updated a page.
- Offline detection is driven by moving a collar's stored receipt time back, not by waiting.
- **Map tiles are stubbed** with a grey square, and any request to another origin fails the test. Leaflet, the application and the API are real; the tile provider is not exercised.
- After each test the database it used must pass SQLite's integrity and foreign key checks and hold no overlapping assignment periods.
- Every test also fails on a server error, an uncaught page error or an unexpected console error.

Locators use roles and labels. The few CSS selectors are for things that have no accessible role, such as map markers.

## Journeys

| File (`frontend/e2e/journeys`) | Covers |
| --- | --- |
| `dashboard` | Figures, loading, failure and recovery |
| `livestock-search` | Debounced search, filters, sorting, pages, address state |
| `livestock-management` | Register, validate, duplicate, edit, conflict, archive |
| `collars` | Register, label, assign, replace, remove, history |
| `farm-map` | Markers, paddocks, selection, staleness, movement history, keyboard alternative |
| `paddock-management` | Draw, type, validate, conflict, retire |
| `paddock-assignments` | Move one and many, rollback, unassign |
| `simulator` | Start, stop, interval, scenarios and recovery |
| `alerts` | Breach, low battery and offline episodes; acknowledgement |
| `live-updates` | Two people, reconnection, lost notices, late and older answers |
| `thresholds` | Save, validate, re-evaluate, conflict |
| `read-only` | A `Production` server: browsing, refusal, monitoring, startup refusal |
| `accessibility` | See [accessibility](accessibility.md) |

The timings in `frontend/e2e/performance` are separate; see [performance](performance.md).

## Limits

- Chromium only. Safari, Firefox and physical devices are not covered.
- The delayed and out-of-order answers in `live-updates` are arranged by holding a real response back in the browser.
