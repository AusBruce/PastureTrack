# PastureTrack – Performance

Measurements for NFR-001 and NFR-005 (PT-026), with the other figures the demonstration depends on. All data is simulated.

## How to measure

```sh
scripts/e2e.sh --project=chromium   # builds the API and the application
cd frontend && npm run perf         # a few minutes; installed Google Chrome
```

The suite (`frontend/e2e/performance`) seeds a throwaway database, starts the Release API serving the production build, and prints `PERF` lines. It runs one test at a time and is not part of CI, because a shared runner is not the environment the targets describe.

## Environment of the recorded run (2 January 2027)

| | |
| --- | --- |
| Machine | MacBook, Apple M2, 8 cores, 8 GB, macOS 26.0 |
| Browser | Google Chrome 159.0.8154.113, headless, 1280×900, no throttling |
| Runtime | Node 24.24.0, .NET SDK 10.0.405 |
| Build | Angular production build; API in Release, `Development` environment |
| Data | Fresh seed: 520 animals, 510 collars, 5,555 readings |
| Other load | Normal desktop use; load average 3.7 to 4.9 |

## NFR-001: dashboard figures under 2 seconds

Five loads, each in a new browser with nothing cached, against an API already running. Time from navigation to all four summary figures on screen:

| Load | 1 | 2 | 3 | 4 | 5 | Median |
| --- | --- | --- | --- | --- | --- | --- |
| ms | 115 | 116 | 106 | 105 | 99 | **106** |

**Met.** The first load after the API started, which also compiles its queries, took 251 ms. The server's own start-up is not part of the figure. An earlier run under heavier load gave 150, 110, 155, 122 and 123 ms (median 123).

## NFR-005: search and filtering within 500 ms

From the person's last keystroke or click to the result on screen, 11 runs each:

| Interaction | Median | 95th percentile |
| --- | --- | --- |
| Livestock search, including its 300 ms debounce | 328 ms | 348 ms |
| Sort by identifier | 34 ms | 51 ms |
| Next and previous page | 33 ms | 35 ms |
| Filter by paddock | 33 ms | 34 ms |
| Filter by collar status | 34 ms | 35 ms |
| A third filter on top of two | 33 ms | 34 ms |
| Alert list by status | 33 ms | 35 ms |

**Met.** With 11 runs the 95th percentile is the slowest of them. Times are read at the next animation frame, so about 33 ms is the floor of the method.

The device list in the application has pages but no search box or filters (FR-007 does not ask for them), so device search and filtering are timed at the API only.

By request, 30 warm runs after the first:

| Request | First | Median | 95th percentile |
| --- | --- | --- | --- |
| Livestock, first page | 75 ms | 2 ms | 3 ms |
| Livestock search | 14 ms | 2 ms | 4 ms |
| Livestock by paddock | 8 ms | 2 ms | 4 ms |
| Livestock by collar status | 8 ms | 2 ms | 3 ms |
| Livestock, three filters, sorted, page 2 of 100 | 12 ms | 3 ms | 3 ms |
| Device search | 6 ms | 2 ms | 4 ms |
| Devices, unassigned | 6 ms | 1 ms | 2 ms |
| Alerts by type and status | 17 ms | 1 ms | 2 ms |
| Resolved alert history | 5 ms | 1 ms | 1 ms |
| Dashboard | 26 ms | 1 ms | 2 ms |
| Map positions (490 animals) | 15 ms | 4 ms | 6 ms |

No index or query was changed: nothing measured is near its target.

## Monitoring and live updates

| Measure | Result |
| --- | --- |
| A report from all 505 reporting collars: generate, store and evaluate | 192 ms median, about 260 ms at worst |
| Save thresholds and re-evaluate every collar | 23 to 29 ms median |
| Move 500 animals and evaluate them | 161 to 356 ms median over three runs, 480 ms at worst |
| Change requested to a new alert on an open alert page | 294 ms median, 354 ms at worst |
| 490 map markers, every collar reporting each 5 s for 20 s | No main-thread task over 50 ms |
| Server restarted to the page live again, server start-up included | 2.7 s |

Not repeated for this release: the offline check over all collars (3 ms) and long histories (1.5 million readings, 102,000 alerts), measured in Sprints 4 and 6; see [telemetry](telemetry.md) and [alerts](alerts.md).

## Bundle size

| Part | Raw | Transfer (estimated) |
| --- | --- | --- |
| Initial JavaScript | 473.65 kB | 115.82 kB |
| Initial styles | 13.84 kB | 2.91 kB |
| **Initial total** (warning budget 500 kB) | **487.49 kB** | **118.73 kB** |

The release adds 1.14 kB to the 486.35 kB measured at its start, for the toolbar fix and the read-only banner; the timings above were taken before those two changes. The largest lazy chunks are 160.18, 112.23, 56.12, 49.42, 42.50 and 36.55 kB (the map page). Pages load on demand.

The initial bundle is almost all framework: Angular core, router and common, and the Material and CDK parts the shell itself uses (button, sidenav, ripple, icon, toolbar, focus handling). Application code is about 25 kB of it. Reducing it would mean replacing parts of the shell, which is not worth doing with 12 kB of budget to spare.

## Database growth

A running simulator is the only thing that grows the database quickly; see [telemetry](telemetry.md#storage-and-performance) for the rate, and [release](release.md) for resetting a demonstration database.
