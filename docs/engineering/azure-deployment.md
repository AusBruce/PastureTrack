# PastureTrack – Azure demonstration

How the public demonstration is set up, deployed, checked, stopped and removed (PT-036 to PT-040). Why it is built this way: [ADR 0009](../architecture/decisions/0009-azure-demonstration.md). The release itself is described in [release.md](release.md). All data is simulated.

## What it consists of

| Resource | Name | Charged |
| --- | --- | --- |
| Resource group, Australia East | `rg-pasturetrack-demo` | No |
| Container Apps environment, Consumption profile only, no log workspace | `cae-pasturetrack-demo` | No fixed fee |
| Container app, 0.5 vCPU, 1 GiB, 0 to 1 replicas | `ca-pasturetrack-demo` | Per second while a replica runs, and per request |
| User-assigned identity for GitHub Actions | `id-pasturetrack-github` | No |
| Budget alert, monthly | `budget-pasturetrack-demo` | No |
| Image, outside Azure | `ghcr.io/ausbruce/pasturetrack` | No, while public |
| GitHub environment, deployable from `main` only | `demo` | No |

The resource group, identity, role assignments and budget are in [infra/bootstrap.bicep](../../infra/bootstrap.bicep), applied by a person. The environment and app are in [infra/main.bicep](../../infra/main.bicep), applied by the workflow.

## Access

GitHub Actions signs in with OpenID Connect: no client secret or password is stored. Azure accepts only a token whose subject is this repository's `demo` environment. GitHub's [immutable subject format](https://docs.github.com/en/actions/reference/security/oidc) includes the owner and repository ids (`repo:OWNER@ID/REPO@ID:environment:demo`), so the bootstrap script reads the prefix from GitHub instead of assuming it.

The identity holds three roles on the resource group and nothing outside it: Container Apps Contributor, Container Apps ManagedEnvironments Contributor and Reader. It cannot assign roles or change the identity or the budget.

## First set-up

Needs the Azure CLI and GitHub CLI, signed in, and Owner on the subscription (role assignments).

```sh
scripts/azure-bootstrap.sh --subscription <subscription-id> --budget-email <address>
```

It is safe to run again. It refuses a resource group of the same name that is not tagged `project=pasturetrack`.

## Deploying

Merge to `main`, wait for CI, then start **Deploy demo** (Actions, or `gh workflow run deploy.yml --ref main`). It:

1. checks that CI passed for the commit;
2. builds the image, [checks its contents](../../scripts/check-image.sh) and smoke-tests it at 0.5 CPU and 1 GiB;
3. pushes it to GHCR;
4. signs in to Azure, validates and previews the change, and stops if anything would be deleted;
5. deploys the image by digest, waits for the revision to be ready and runs [azure-verify.sh](../../scripts/azure-verify.sh) against the public address.

### First publication

Azure pulls the image without credentials, so the package must be public. **A public package cannot be made private again.** On the first run, if the deploy job reports that the image cannot be pulled anonymously: open the package on GitHub (profile, Packages, `pasturetrack`), Package settings, Danger Zone, Change visibility, Public, then re-run the failed job.

## Checking

```sh
scripts/azure-verify.sh https://<address>   # from outside; changes nothing
az extension add --name containerapp         # needed once for the commands below
az containerapp logs show -g rg-pasturetrack-demo -n ca-pasturetrack-demo --follow   # live only; nothing is kept
az containerapp replica list -g rg-pasturetrack-demo -n ca-pasturetrack-demo --query 'length(@)'   # does not wake the app
```

## Behaviour to expect

- **Cold start.** After about five idle minutes the replica is removed. The next request waits while a new one pulls the image, starts and seeds the farm.
- **Data.** Each new replica has a fresh simulated farm. Nothing a previous one recorded survives.
- **Telemetry.** A report every 120 seconds, kept for 24 hours, plus the newest reading of each collar and each animal. Cleanup runs every ten minutes. The simulator pauses at 1,000,000 stored readings, a backstop well above a day's readings (about 364,000 with 505 collars).
- **Open pages.** A visible page keeps a live connection and so keeps the replica running. A page hidden for five minutes disconnects and reconnects when shown.

## Cost

Rates for Australia East, Consumption, read from the [Azure Retail Prices API](https://learn.microsoft.com/en-us/rest/api/cost-management/retail-prices/azure-retail-prices) on 2 January 2027: US$0.000034 a vCPU-second, US$0.000004 a GiB-second and US$0.40 a million requests, about A$0.12 for an hour of this replica. Each calendar month [180,000 vCPU-seconds, 360,000 GiB-seconds and 2 million requests are free](https://learn.microsoft.com/en-us/azure/container-apps/billing), **per subscription**: about 100 hours of this replica, shared with anything else in the subscription.

| Running time in a month | Estimate |
| --- | --- |
| Occasional visits, under 100 replica-hours | A$0 |
| 200 replica-hours | about A$12 |
| Always running, 720 hours | about A$72 |

A page left open and visible, or crawlers arriving every few minutes, would move towards the last row. Outbound traffic is [free up to 100 GB a month](https://azure.microsoft.com/en-us/pricing/details/bandwidth/). Nothing here has a fixed charge, but **no figure is guaranteed**: prices and allowances change.

The budget alert emails at 50% and 100% of A$5, and when the month is forecast to exceed it. **It warns; it stops nothing**, and cost data arrives hours late.

## Rollback

Start **Deploy demo** with `image_digest` set to an earlier `sha256:…` from a previous run's summary. Each replica creates its own database, so there is no migration to undo.

## Stopping and removing

```sh
# Stop serving. With no traffic the app scales to zero. The next deployment turns ingress on again.
az containerapp ingress disable -g rg-pasturetrack-demo -n ca-pasturetrack-demo

# Remove everything in Azure that belongs to this project, and nothing else.
az group delete --name rg-pasturetrack-demo

# Then, on GitHub: the deployment settings, and the image if wanted.
gh api --method DELETE repos/AusBruce/PastureTrack/environments/demo
```

Delete the package from its settings page on GitHub. The Azure resource providers stay registered; registration costs nothing.

## Limitations

- One replica, no redundancy, no durable data, no monitoring while idle.
- No rate limiting or web application firewall.
- No custom domain; the address is the platform's.
- Map tiles come from OpenStreetMap's public service, under its usage policy, which suits light use only.
- Logs can be watched but are not stored.
