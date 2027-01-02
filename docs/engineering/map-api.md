# Farm map and movement history

Implemented by PT-014 (FR-003), PT-015 (FR-004) and PT-017 (FR-015). All reads; none changes data, and all work in read-only mode.

## Freshness

A position is shown as **stale** (BR-013) if the animal's stored stale mark is set, its collar is not online or is gone, the reading predates the current assignment, or it was **recorded** more than `Monitoring:LocationFreshnessMinutes` ago (5, proposed, Q3). The one rule is `LocationPolicy` in the Domain; the map, livestock detail and device detail use it.

## `GET /api/v1/map/positions`

`dataSetId`, `asOfRevision`, `timeZone`, `generatedAt`, `freshnessMinutes`, `activeAnimals`, `withoutLocation` and `items`: `id`, `identifier`, `name`, `type`, `latitude`, `longitude`, `recordedAt`, `isStale`, `collarStatus`, `collarIdentifier` and `revision`.

- The position is the one stored on the **animal**, which only its open assignment moves. A collar's own position is never copied onto a new wearer.
- Archived animals are left out. Animals with no position are counted, not plotted at zero.
- One query in one read transaction.

## `GET /api/v1/map/paddocks`

`id`, `name`, `boundary` (vertices as `latitude`, `longitude`, in order) and `assignedAnimals`, the open assignments of animals in the herd. A stored boundary that cannot be drawn, including a vertex missing a coordinate, is `null`. Assignment is not containment. `GET /api/v1/paddocks` (names for filters) is unchanged.

## `GET /api/v1/config`

`tiles` (`url`, `attribution`, `attributionUrl`, `maxZoom`, or `null`), `refreshSeconds` (`Monitoring:MapRefreshSeconds`, 10, proposed, Q9) and `reconcileSeconds` (`Monitoring:ReconcileSeconds`, 30; see [live updates](live-updates.md#reconciliation)).

## `GET /api/v1/livestock/{id}/movements`

Query: `from`, `to` (farm-local `yyyy-MM-ddTHH:mm[:ss]`, no offset; or a UTC instant ending in `Z`, with seconds, exactly as `from` and `to` come back, which is how the default range is paged without moving), `page` (from 1), `pageSize` (1 to 5,000, default 5,000). Returns `subject`, `timeZone`, `from`, `to` (UTC), `fromLocal`, `toLocal`, `gapMinutes`, `page`, `pageSize`, `totalCount` and `points`, oldest first: `latitude`, `longitude`, `recordedAt`, `deviceId`, `deviceIdentifier`, `break`.

- The readings are those **attributed to the animal**, whichever collar sent them. Archived animals are included. `404` for an unknown animal.
- Without a range it is the last 24 hours. A range is at most 31 days of farm-clock time; longer, reversed or unreadable ranges are `400`, never silently shortened. Both ends are included, to the precision given.
- **Daylight saving.** A repeated time means the earlier instant in `from` and the later in `to`; a skipped time means the instant the clocks jumped.
- `break` says why no line should join a point to the one before: `CollarChange` (another collar or assignment) or `Gap` (more than `Monitoring:HistoryGapMinutes`, 10, proposed, Q3). It is worked out across page boundaries too.

## Map interface

- Leaflet 1.9.4, loaded only with the map and history pages; its stylesheet is an asset fetched with the first map. One component, `shared/map/map-canvas.ts`, touches Leaflet.
- **Coordinates** are WGS 84 degrees and always named `latitude` and `longitude` in the API. Leaflet's `[lat, lng]` order is produced only by `toLatLng` in `shared/map/geo.ts`. NetTopologySuite, on the server, uses x = longitude.
- Positions are read every `refreshSeconds` while the page is open and visible, one request at a time, and not at all elsewhere. Markers are updated by key, so a refresh keeps the view and selection. Announced positions and [live updates](live-updates.md) move markers between those reads.
- Stale markers differ in **shape** (hollow diamond) as well as colour. Markers are not tab stops: the searchable list and paddock list reach the same details by keyboard.
- The history page draws each unbroken stretch separately with start and end marks, and lists stretches and readings as text.

### Background tiles

`Map` configuration sets `TileUrl` (HTTPS; empty for no background), `Attribution`, `AttributionUrl` and `MaxZoom`. The default is OpenStreetMap's standard tile server, for light development use under its [tile usage policy](https://operations.osmfoundation.org/policies/tiles/): visible attribution, the browser's `Referer`, normal caching, no bulk download or prefetching, and no service guarantee. A public deployment needs its own review. If tiles fail, the page says so and keeps working. Automated checks must stub tile requests, never call the real server.

## Performance

Measured on an 8 GB, 8 core Mac with other programs running, Release build, local SQLite holding 1.5 million readings, sequential requests:

| Request | Median | p95 | Size |
| --- | --- | --- | --- |
| Map positions, 490 animals | 11 ms | 20 ms | 116 KiB |
| Map paddocks, 8 | 2 ms | 9 ms | 2 KiB |
| Movements, 2,771 readings (one page) | 11 ms | 15 ms | 390 KiB |
| Movements, first page of 5,000 from 89,172 | 65 ms | 163 ms | 703 KiB |
| Movements, last page (18) | 45 ms | 77 ms | 587 KiB |

Each uses an existing index (`IX_DeviceAssignments_ActiveLivestock`, `IX_Telemetry_LivestockId_RecordedAt`); no migration was added. Browser rendering time was not measured.
