# PastureTrack – Demonstration guide

A three to five minute walk-through for a portfolio presentation. All data is simulated.

## Before you start

```sh
cd backend
dotnet run --project src/PastureTrack.Api -- seed          # once, on an empty database
Monitoring__OfflineCheckSeconds=5 dotnet run --project src/PastureTrack.Api
```

```sh
cd frontend && npm start                                   # http://localhost:4200/
```

Open two browser windows side by side: one on `/alerts?status=Active`, one on `/map`.

## Walk-through

| Minute | Do | Point out |
| --- | --- | --- |
| 0:00 | Open `/dashboard` | Livestock, collar health and active alerts; **Live** and **Simulated data** in the top bar |
| 0:30 | `/livestock`: search `LV-001`, open an animal | Debounced search kept in the address; collar, paddock and last position |
| 1:00 | On the map, choose an animal that has a collar and a paddock. Set **Seconds between reports** to 5 and **Start** | Markers move without a refresh; stale positions have another shape and say so |
| 1:30 | Under its scenarios, **Leave paddock** | A boundary breach appears in the other window by itself: the server decides, not the browser |
| 2:00 | **Acknowledge** it | It stays active: acknowledging is not resolving |
| 2:20 | **Back to normal** | The animal walks back; once inside, the alert resolves on its own |
| 2:50 | **Low battery**, then **Back to normal** | One alert per episode, raised and resolved by the server |
| 3:20 | Stop the API, then start it again | The status changes, then the pages reconnect and catch up |
| 3:50 | Read-only: restart the API with `ReadOnly__Enabled=true` and `Simulator__AutoStart=true`, reload | The banner; no change controls; monitoring carries on. `curl -X POST http://localhost:5228/api/v1/livestock` answers `403` |

For an offline alert, set **Offline after** to 1 minute on `/settings`, choose **Stop reporting**, and wait a little over a minute.
