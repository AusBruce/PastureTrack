# PastureTrack – Code Quality and Testing Standards

Related: [Testing strategy](../architecture/testing-strategy.md) · [Business rules](../product/business-rules.md) · [GitHub workflow](github-workflow.md)

## Commands

Run from the repository root. Each needs the prerequisites in the [README](../../README.md).

| Task | Check | Fix what can be fixed |
| --- | --- | --- |
| Frontend formatting and linting | `scripts/quality.sh frontend` | `scripts/quality.sh frontend --fix` |
| Backend formatting and static analysis | `scripts/quality.sh backend` | `scripts/quality.sh backend --fix` |
| Secret scan | `scripts/quality.sh secrets` | – |
| All of the above | `scripts/quality.sh` | `scripts/quality.sh --fix` |

These do not run tests. Run `npm test -- --watch=false` and `npm run build` in `frontend/`, and `dotnet test -c Release` in `backend/`. [CI](../../.github/workflows/ci.yml) runs the same quality commands, the frontend build and all tests, and never applies fixes.

## What is checked

| Area | Tool and configuration |
| --- | --- |
| Frontend formatting | Prettier (`frontend/.prettierrc`) |
| Frontend linting | ESLint with typescript-eslint strict type-checked rules and angular-eslint, including template accessibility (`frontend/eslint.config.mjs`) |
| Frontend boundaries (NFR-003) | dependency-cruiser: no cycles, no feature importing another, no `api`, `core`, `layout` or `shared` code importing a feature (`frontend/.dependency-cruiser.cjs`) |
| Backend formatting | `dotnet format` (`backend/.editorconfig`) |
| Backend static analysis | Built-in .NET analyzers, `latest-recommended`, warnings are errors (`backend/Directory.Build.props`) |
| Domain boundary (NFR-003) | `DomainDependencyTests` in the Domain test project |

Template accessibility rules catch only some problems; they do not show that NFR-006 is met.

Boundaries between backend feature folders have no automated check yet, because no feature folders exist. The ticket that adds the second one should choose it.

Change a rule in its configuration file, with the reason. Suppress a single finding only with a comment that explains why.

## Testing conventions

| Topic | Frontend (Vitest) | Backend (xUnit v3) |
| --- | --- | --- |
| Location | `*.spec.ts` beside the source file | `tests/<Project>.Tests/`, one class per subject |
| Name | `describe` the subject; `it('should …')` | A sentence with underscores: `Unknown_path_returns_problem_details` |
| Time | Fake timers | Fake `TimeProvider` |
| Data and services | `TestBed`, `HttpTestingController` | `WebApplicationFactory`; a temporary SQLite file, never the EF Core in-memory provider |

- Tests are deterministic and use no external services.
- Do not add production endpoints or switches only for tests.
- Test boundary values on both sides, and at the boundary itself.
- Do not weaken or skip a test to make a build pass.

## Business rule traceability

Every test of a business rule carries its ID, written `BR-nnn`, so that one search finds them all.

```csharp
[Fact]
[Trait("Rule", "BR-006")]
public void Battery_at_exactly_the_threshold_raises_no_alert() { }
```

```ts
describe('BR-012 farm time display', () => { /* … */ });
```

- Find the tests for a rule: `git grep -n "BR-006" -- backend/tests "frontend/src/**/*.spec.ts"`
- Run the backend tests for a rule: `dotnet test --filter "Rule=BR-006"`
- A Pull Request that implements a rule adds its tests and names the rule.

Which tests check which rule, with the gaps, is in [business rule traceability](business-rule-traceability.md) (NFR-007). The planned test level for each rule is in the [testing strategy](../architecture/testing-strategy.md#rule-mapping).

## Committed secrets

Two layers:

1. **GitHub secret scanning and push protection**, enabled on the repository. It recognises known provider formats.
2. **gitleaks**, run by `scripts/quality.sh secrets` over committed history, staged and unstaged changes. Verified with version 8.30.1. Install it with `brew install gitleaks`, or set `GITLEAKS` to the binary's path. Untracked files are scanned once staged.

A scan cannot prove that no secret exists. If one is committed, revoke it first; removing it from history is not enough.

The CI `secrets` job downloads gitleaks 8.30.1, verifies its SHA-256 checksum and scans the full history of every fetched branch, so a finding on any branch fails the check. To upgrade, change the version and checksum together in the workflow.
