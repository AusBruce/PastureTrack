# Livestock list

Introduced in PT-011 (FR-005 list, FR-006). The detail view (AC-005.2, AC-005.4) is PT-012.

## Contract

`GET /api/v1/livestock` changes nothing. It returns animals that are not archived.

| Parameter | Values | Default |
| --- | --- | --- |
| `search` | Part of an identifier or name, up to 100 characters | none |
| `paddockId` | A paddock key | none |
| `type` | `Cattle`, `Sheep` | none |
| `collarStatus` | `Online`, `Offline`, `AwaitingFirstSignal`, `Unassigned` | none |
| `alertState` | `Active`, `None` | none |
| `sort` | `identifier`, `name`, `paddock`; prefix `-` to reverse | `identifier` |
| `page` | 1 to 1,000,000 | 1 |
| `pageSize` | 1 to 100 | 25 |

Names of values ignore case and a blank parameter is the same as none. Anything else is `400` Problem Details with an `errors` entry per field. An unknown `paddockId` matches nothing.

```json
{
  "items": [
    {
      "id": 1,
      "identifier": "LV-0001",
      "name": "Willow 1",
      "type": "Cattle",
      "paddockId": 4,
      "paddockName": "North Ridge",
      "collarIdentifier": "COL-1001",
      "collarStatus": "Online",
      "activeAlertCount": 0
    }
  ],
  "page": 1,
  "pageSize": 25,
  "totalCount": 520
}
```

`totalCount` counts every match, not just the page. A page past the end has no items and the same `totalCount`.

`GET /api/v1/paddocks` returns `[{ "id", "name" }]` ordered by name, for the paddock filter.

## Rules

- **Current assignments only.** Ended collar and paddock assignments are ignored, so an animal appears once.
- **Collar status** follows the dashboard's rules (BR-007, A7, Q17) with the farm's threshold and one clock reading per request. It describes worn collars, so these counts differ from the dashboard's collar cards, which include unassigned collars.
- **Active alerts** are unresolved alerts **about the animal**: today, boundary breaches. Low battery and offline alerts are about collars and are not counted against the animal wearing one, so a previous wearer's history never moves. This is an interpretation of the data model, open to revision.
- **Search** matches part of the text, with no wildcards, and ignores case for accented letters as well as ASCII. SQLite's own functions fold ASCII only, so the application registers `pt_fold` on each connection; it exists only there, not in the `sqlite3` shell.
- **Sorting** ignores the case of names, by the same folding. Missing names and paddocks come last in both directions; ties are ordered by identifier. Text is compared character by character, so `Willow 10` comes before `Willow 2`, and accented letters come after `Z`.

The handler counts and reads the page in one deferred transaction, and filters, sorts and pages in SQL using the existing indexes.

## In the application

The address holds the query, for example `/livestock?search=CT&type=Cattle&sort=-name&page=2`. Defaults are left out and values that are not understood are removed.

- Search applies 300 ms after typing stops and replaces the history entry. Filters, sorting and paging apply at once and add one.
- Changing the search, a filter, the sort or the page size returns to page 1.
- A newer query cancels the request for an older one.
- A page past the end moves to the last page.
- If only the paddock list fails, the animals still show and the paddock filter offers its own retry.
- From 768 px the list is a table with sortable headers; below that it is cards, with filters and sorting behind a button.

## Performance (NFR-005)

Measured in PT-011 on the seeded database (520 active animals), Release build on the developer's Mac, 50 sequential requests per case straight to the API: medians 2.1 to 4.6 ms, slowest single request 68 ms. In the application a search also waits the 300 ms debounce. These figures are from one machine, not a benchmark.

Tests: `LivestockListTests.cs`, `livestock-query.spec.ts`, `livestock-page.spec.ts`.
