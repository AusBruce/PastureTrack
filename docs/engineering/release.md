# PastureTrack – Release and deployment

How a release is built, run, checked and rolled back (PT-027). Deploying the public demonstration is described in [azure-deployment.md](azure-deployment.md).

## What a release is

The built Angular application and the ASP.NET Core API, served together from one origin by one process, with a SQLite file beside it. Deep links, `/api/v1`, `/hubs/monitoring`, `/health` and `/health/ready` are on the same address.

| Form | Built by | Needs to run |
| --- | --- | --- |
| Container image | `Dockerfile` | A container host |
| `artifacts/pasturetrack-<version>.tar.gz` | `scripts/release.sh <version>` | The ASP.NET Core 10 runtime |

Both leave out `appsettings.Development.json`, the only file that makes the server writable. The image runs as the non-root `app` user and contains no SDK, Node.js, source or database.

```sh
docker build --build-arg VERSION=0.7.0 --build-arg COMMIT=$(git rev-parse HEAD) -t pasturetrack:0.7.0 .
docker run --rm -p 8080:8080 -v pasturetrack-data:/data pasturetrack:0.7.0
scripts/smoke.sh http://localhost:8080
```

## The release workflow

`.github/workflows/release.yml` runs only when started by hand (Actions, **Release**, **Run workflow**), with a version and optionally the commit, tag or branch. It runs the quality checks, all tests and browser journeys, builds and smoke-tests the archive and the image, records the commit, and keeps the archive and its checksum as a workflow artifact for 30 days. It creates no tag, GitHub Release or registry image, and has no deployment step; `deploy.yml` does that [separately](azure-deployment.md#deploying). GitHub offers a manual workflow only once its file is on the default branch.

## Configuration

Environment variables; `__` separates sections. The image sets the values marked *image*.

| Variable | Default | Purpose |
| --- | --- | --- |
| `ASPNETCORE_ENVIRONMENT` | `Production` | Never `Development` on a reachable server |
| `ASPNETCORE_URLS` / `ASPNETCORE_HTTP_PORTS` | 8080 in the image | Listening address |
| `Database__Path` | `App_Data/pasturetrack.db`; image `/data/pasturetrack.db` | The database file, on a local disk |
| `Database__InitialiseDemo` | `false`; image `true` | Apply migrations at start and seed the simulated farm **only if the database is empty** |
| `Simulator__AutoStart` | `false`; image `true` | Start reporting at start-up |
| `Simulator__IntervalSeconds` | 30; image 120 | 5 to 600 |
| `Simulator__MaxStoredReadings` | 0 (no limit); image 1,000,000 | The most readings held; see [retention](telemetry.md#retention) |
| `Telemetry__RetentionHours` | 0 (keep everything); image 24 | Older simulated readings are removed, except each collar's newest |
| `ReadOnly__Enabled` | read-only | Do not set it. `false` outside `Development` stops the server from starting |
| `AllowedHosts` | `*` | Set to the public host name |
| `Map__TileUrl` and `Map__Attribution` | OpenStreetMap | Check the provider's usage policy before a public deployment |

## The demonstration database

- **First start:** created, migrated and seeded with the simulated farm. **Later starts:** kept as it is; pending migrations are applied. It is never reseeded.
- **Size:** about 198 bytes a reading. At 120 seconds with some 505 collars a day is about 364,000 readings, roughly 72 MB, and only that much is kept.
- **Reset** (deletes the demonstration data): stop the container, remove its volume (`docker volume rm pasturetrack-data`), start again.
- **Backup:** stop the server and copy `pasturetrack.db` with any `-wal` and `-shm` files, or use SQLite's online backup (`sqlite3 pasturetrack.db ".backup copy.db"`). Do not copy the main file alone while the server runs.
- **Recovery:** stop the server, put the copy in place without old `-wal` or `-shm` files, start.

## Health, logs and diagnosis

- `/health` says the process is alive. `/health/ready` is 200 only when the database exists and its schema is current. Neither shows why; the log does.
- Logs are JSON lines on standard output with UTC timestamps and levels. The first names the version, source commit, environment and whether the server is read-only.
- Every error response carries a `traceId` that also appears in the log entries of that request. No stack trace or file path is returned.
- A failed start exits with a non-zero code and a `Critical` entry.

## After every deployment

Run `scripts/smoke.sh <address>`. It checks health, the application and a deep link, that the server says it is read-only and refuses writes (read-only rule 4), and that the hub negotiates. It changes nothing.

## Rollback

1. Deploy the previous image or archive.
2. Run `scripts/smoke.sh` against it.
3. Migrations only go forward. If the newer release added one and the older build fails against the database, reset the demonstration database or restore the backup taken before the upgrade.

## Azure

The demonstration runs on Azure Container Apps, scaling from zero to one replica, with a disposable database: [azure-deployment.md](azure-deployment.md) and [ADR 0009](../architecture/decisions/0009-azure-demonstration.md).

## Not done

No custom domain, rate limit or application monitoring. The release workflow has not run on GitHub; its scripts and the image were exercised locally.
