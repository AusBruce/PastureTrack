# PastureTrack – Release and deployment

How a release is built, run, checked and rolled back (PT-027). **Nothing is deployed, and no cloud resource exists.** Deploying needs separate authorisation.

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

`.github/workflows/release.yml` runs only when started by hand (Actions, **Release**, **Run workflow**), with a version and optionally the commit, tag or branch. It runs the quality checks, all tests and browser journeys, builds and smoke-tests the archive and the image, records the commit, and keeps the archive and its checksum as a workflow artifact for 30 days. It creates no tag, GitHub Release or registry image, and has no deployment step. GitHub offers a manual workflow only once its file is on the default branch.

## Configuration

Environment variables; `__` separates sections. The image sets the values marked *image*.

| Variable | Default | Purpose |
| --- | --- | --- |
| `ASPNETCORE_ENVIRONMENT` | `Production` | Never `Development` on a reachable server |
| `ASPNETCORE_URLS` / `ASPNETCORE_HTTP_PORTS` | 8080 in the image | Listening address |
| `Database__Path` | `App_Data/pasturetrack.db`; image `/data/pasturetrack.db` | The database file, on a local disk |
| `Database__InitialiseDemo` | `false`; image `true` | Apply migrations at start and seed the simulated farm **only if the database is empty** |
| `Simulator__AutoStart` | `false`; image `true` | Start reporting at start-up |
| `Simulator__IntervalSeconds` | 30; image 60 | 5 to 600 |
| `Simulator__MaxStoredReadings` | 0 (no limit); image 2,000,000 | The simulator stops at this many readings |
| `ReadOnly__Enabled` | read-only | Do not set it. `false` outside `Development` stops the server from starting |
| `AllowedHosts` | `*` | Set to the public host name |
| `Map__TileUrl` and `Map__Attribution` | OpenStreetMap | Check the provider's usage policy before a public deployment |

## The demonstration database

- **First start:** created, migrated and seeded with the simulated farm. **Later starts:** kept as it is; pending migrations are applied. Nothing is ever deleted or reseeded.
- **Growth:** about 198 bytes a reading. At 60 seconds with some 505 collars, about 145 MB a day. The 2,000,000 limit stops the simulator after about three days, at roughly 400 MB. After that the collars show as offline.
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

## Azure: an initial approach, not provisioned

A single instance, because SQLite is a local file and SignalR has no backplane here.

| Topic | Intended choice and limit |
| --- | --- |
| Host | One Linux container: Azure App Service (custom container) or Azure Container Apps with exactly one replica. No scale-out, no scale-to-zero, which would stop monitoring |
| Database | The container's own local disk, treated as disposable: a replaced or restarted instance starts a fresh demonstration farm. That disk is not durable. App Service's `/home` and Azure Files are network shares, where SQLite locking and WAL are not reliable; do not put the database there. If history must survive, use a small virtual machine with an attached disk instead |
| Network | TLS ends at the platform; the app listens on HTTP/1.1. Turn WebSockets on; the fallback transports also work |
| Probes | Liveness `/health`, readiness `/health/ready` |
| Logs | Standard output to the platform's log service |
| Cost | Driven by the always-running instance, outbound traffic, log ingestion and the image registry. Check current prices before choosing; none are quoted here |
| Abuse | No rate limiting in the application. Add it at the platform edge before publicising an address |

## Not done

No deployment, cloud resource, registry push, custom domain, TLS certificate, rate limit or monitoring alert. The release workflow has not run on GitHub; its scripts and the image were exercised locally.
