# PastureTrack – GitHub Workflow

Related: [CLAUDE.md](../../CLAUDE.md) (step-by-step rules) · [Sprint roadmap](../planning/sprint-roadmap.md) · [Backlog index](../planning/product-backlog.md)

Repository: [AusBruce/PastureTrack](https://github.com/AusBruce/PastureTrack) · Board: [PastureTrack — Product Development](https://github.com/users/AusBruce/projects/1)

## Sources of truth

| Maintained in GitHub | Maintained in Markdown |
| --- | --- |
| Status, priority, story points, sprint, dependencies, acceptance criteria | Requirements, business rules, architecture and decisions |

## Status

Project statuses are Backlog, Ready, In Progress, In Review and Done. GitHub issue statuses are in public preview. The automatic moves below depend on the [board settings](#board-settings) and are intended behaviour until observed.

| Transition | How |
| --- | --- |
| New issue → Backlog | Auto-add and "Item added" workflows |
| → Ready | By hand; "Ready" exists only on the project |
| Start work → In Progress | Set on the issue when work starts |
| Pull Request ready → In Review | Linked, ready Pull Request |
| Pull Request back to draft, closed unmerged or unlinked → In Progress | Issue status sync |
| Changes requested or failed CI | No move; convert to draft when reworking |
| Merge with `Closes #n` → Done | Issue closes; "Item closed" workflow |
| Reopened → Backlog | "Item reopened" workflow, then by hand |
| Cancelled ("Not planned") | Archive the item so it is not shown as Done |

- A push or passing checks never move an item to Done.
- Dragging an item to Done closes its issue, so only a human does it.
- "Auto-close issue" stays off.
- Where a ticket needs several Pull Requests, only the final one says `Closes #n`.

## Pull Requests

- One branch and one Pull Request per ticket; open as draft and mark ready after local validation.
- Use the [template](../../.github/pull_request_template.md) and include `Closes #<issue number>`.
- Merge commits only, titled from the Pull Request. A human reviews and merges.

## Board settings

GitHub provides no API for these, so they are set by hand in the project:

- Turn on **Sync with issue status**.
- Enable the workflows "Item added to project", "Item closed", "Item reopened", "Pull request linked to issue" and "Auto-add to project" (filter `is:issue is:open`). The board holds issues only.
- Views:

| View | Layout | Filter | Group | Sort |
| --- | --- | --- | --- | --- |
| Product Backlog | Table | `-status:Done` | Sprint | Ticket ID |
| Current Sprint | Board | `sprint:"Sprint 0"` | Status columns | Ticket ID |
| Roadmap | Table (timeline once dates exist) | None | Sprint | Ticket ID |
| Completed Work | Table | `status:Done` | Sprint | Ticket ID |
| Epic Overview | Table with point sums | None | Epic | Ticket ID |

At the start of each sprint, change the Current Sprint filter.

## Repository settings

- Public; Issues and Projects on; Wiki and Discussions off. No licence, so all rights are reserved.
- Merge commits only; squash, rebase and auto-merge off; branches deleted after merge.
- Secret scanning, push protection and Dependabot alerts on; the Actions token is read-only by default.
- Ruleset "Protect main": Pull Request required, conversations resolved, force-push and deletion blocked, no bypass actors. No approvals are required because authors cannot approve their own Pull Request.
- The [CI workflow](../../.github/workflows/ci.yml) reports the checks `frontend`, `backend` and `secrets`. Avoid path filters that would leave required checks pending.

## Required status checks

PT-006 does not change the ruleset. To require CI before merging, the owner edits it by hand:

1. Open **Settings → Rules → Rulesets → Protect main**.
2. Add **Require status checks to pass**.
3. Add `frontend`, `backend` and `secrets`, with **GitHub Actions** as the source.
4. Save, keeping the existing rules.

Do not require an AI review; it is advisory. Renaming a job in the workflow means updating this list and the ruleset together.

**Limitation:** AI tools using the owner's login have the owner's permissions, so GitHub cannot stop them merging or changing rules. The control is the written instructions, human review and the deny rules in [.claude/settings.json](../../.claude/settings.json), which reduce accidents but are not a security boundary.

## Codex review

[AGENTS.md](../../AGENTS.md) holds the review instructions. Comments are advisory.

1. Connect the repository to Codex and install its GitHub app.
2. In the [Codex code review settings](https://chatgpt.com/settings/code-review), turn on automatic review for the repository.
3. Confirm that a review appears on a Pull Request.

`@codex review` in a Pull Request comment requests a review by hand. Automatic review is **not verified** until one is observed.
