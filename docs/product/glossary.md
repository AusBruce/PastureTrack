# PastureTrack – Glossary

Related: [Product requirements](product-requirements.md) · [Business rules](business-rules.md)

## Agricultural terms

| Term | Definition |
| --- | --- |
| Farm | A property on which livestock operations are carried out. |
| Paddock | A defined area of a farm used to hold or graze livestock. In PastureTrack its boundary is virtual. |
| Livestock | Farm animals, such as cattle or sheep, tracked individually. |
| Herd / mob | A group of animals managed together. "Mob" is common Australian usage. |
| Grazing area | Land on which livestock feed; usually one or more paddocks. |
| Rotational grazing | Moving animals between paddocks to let pasture recover. |

## Devices and location

| Term | Definition |
| --- | --- |
| Collar (GPS collar) | A wearable device that reports an animal's location and the device's health. Simulated in this project. |
| Device identifier | The unique code identifying a collar. |
| Telemetry | Data sent by a device: location, battery level and the time of the reading. |
| GPS | Global Positioning System; satellite-based positioning. |
| WGS 84 | The coordinate reference used for GPS latitude and longitude. |
| Geofence | A virtual geographic boundary against which positions are checked. A paddock boundary is a geofence. |
| Boundary breach | A valid, current location outside the animal's assigned paddock. |
| Connectivity | Whether a device is online or offline, based on recent telemetry. |
| Offline | No telemetry received for more than the offline threshold (default 15 minutes). |
| Low battery | A battery level below the low battery threshold (default 20%). |
| Current location | A location recent enough to represent where the animal is now. |
| Stale location | The last known valid location of an offline device; it may no longer be where the animal is. |

## Alerts

| Term | Definition |
| --- | --- |
| Alert | A record that an abnormal condition has occurred. |
| Active alert | An alert that has not been resolved, whether or not it is acknowledged. |
| Alert acknowledgement | A user recording that they have seen an alert. It does not fix the condition. |
| Alert resolution | Closure of an alert because the underlying condition has cleared. |
| Subject | What an alert is about: an animal or a device. |

## Product and technical terms

| Term | Definition |
| --- | --- |
| KPI | Key performance indicator; a headline measure shown on the dashboard. |
| Assignment | A time-bounded link between an animal and a collar or paddock. |
| Assignment history | Past and current assignments with their start and end times. |
| Archive | Retiring a record from current operations while keeping its history. |
| Read-only mode | A mode in which data can be viewed but visitors cannot change it. |
| Public demonstration | A publicly reachable portfolio deployment, which must be read-only. |
| GitHub Flow | A branch-based workflow: branch from `main`, open a Pull Request, review and merge. |
| Pull Request (PR) | A proposal to merge a branch, used for review and automated checks. |
| Conventional Commits | A commit message format such as `feat(scope): description`. |
| Seed data | Simulated records loaded to populate the application. |
| Simulator | The component that generates artificial telemetry. |
| MVP | Minimum viable product; here, all Must Have requirements. |
| MoSCoW | Prioritisation into Must, Should, Could and Won't Have. |
| CRUD | Create, read, update and delete. |
| Signals | Angular's primitive for synchronous reactive state. |
| RxJS | A library for composing asynchronous event streams. |
| SignalR | An ASP.NET Core library for pushing real-time updates to clients. |
| CI/CD | Continuous integration and continuous delivery or deployment. |
| UTC | Coordinated Universal Time, the storage standard for timestamps. |
| WCAG | Web Content Accessibility Guidelines. |
