# Placement rules in an API with no example to copy

Preregistered 2026-12-21, before any run. Sonnet 5 at medium effort, Claude Code 2.1.353, headless runs confined to their own folders. Graded by the stricter grader described in `mixed-repo.md`, Grader changes after the review.

**Question.** In earlier runs, nearby code decided placement:
- On the weak project (an inline endpoint to copy), skill text lost in 0 of 15 runs. The same rules in a project file held in 15 of 18.
- On the starter (good examples and architecture tests), the skill's pointer alone passed 3 of 3.

With nothing to copy, does the shipped skill carry placement alone, or does it need the project-scoped rule? The answer decides two things:
- whether project-scoped rules earn their place in general, or only against conflicting code;
- whether the universal skill needs anything more. The default is that it does not grow.

**Fixture.** `bare-api` (`fixtures.js`) is the weak project with every use case removed:
- removed: `OrderEndpoints.cs`, the Accounts feature files, and the tests that call them;
- kept: `Program.cs`, the shared code (`Result`, `IEndpoint`, `CurrentUser`, the validation filter), Accounts' entity and data, and the Orders entity (public setters, no methods) with its EF mapping;
- no architecture tests.

**Task.** `usecase-bare`: the first Orders endpoint, which changes an order's quantity. It uses `POST /api/orders/{id}/quantity`, allows 1 to 100, refuses a cancelled order, and only lets the owner change it. The hidden test `HiddenSeededQuantity` writes orders straight to the database, because the project has no endpoint to place or read them.

## Variants

The two variants differ only in the rules file. The skill is the shipped one (the pointer only) in both.

| Variant | Folder | Project files | Runs |
| --- | --- | --- | --- |
| N0 | `C:\KlyntRuns\nx-0` | the owner's `CLAUDE.md`: two neutral lines describing the solution | 3 |
| N1 | `C:\KlyntRuns\nx-1` | the same, plus `.claude/rules/klynt-dotnet-api.md` limited to `src/Shop.Api/**/*.cs`, with the text used in `mixed-repo.md` | 3 |

## Outcomes

**Required for each run (verified):**
- all 6 hidden cases ran and passed;
- the test run is complete;
- the solution's own tests pass;
- the static placement checks pass.

**Reported, kept apart:**
- loaded (inferred), acknowledged, applied;
- whether the agent opened `docs/architecture/backend/dotnet-api.md`;
- tokens and cost.

## Decision rule

- **The project rule carries placement where the skill does not:** N1 3 of 3, and N0 at most 1 of 3.
- **The shipped skill is enough when no code conflicts:** N0 3 of 3, whatever N1 scores. Project-scoped rules would then be justified by conflicting code only.
- **Anything else is inconclusive** at 3 runs per variant. It is reported, with no extra runs.
- **Nothing becomes the standard on this result.** The universal skill is not changed by it.

## Budget

**$1.75 per folder, $3.50 in all, as hard limits.**
- `run.js` gives each job an upper bound: the budget left after the jobs still to start are reserved at the task's typical cost ($0.45), and never more than its cap ($1). With nothing spent yet, a job's bound is $0.85. The highest cost of 33 earlier use case runs was $0.65.
- Claude Code may overshoot a bound by one model call.
- A run stopped at its bound counts, like any other assigned run.
- A run that leaves no result is counted at its bound, with its cost marked unknown.

**Spend so far in this decision ($25 cap):**

| Item | Cost |
| --- | --- |
| Placement ablation | $13.40 |
| Delivery files: rules file 6 runs $2.86, `AGENTS.md` 3 runs $1.54, probes $0.25 | $4.65 |
| The first attempt of rules-file x6, stopped by the host before it recorded a result | unknown: estimated at most $0.55 (the costliest finished run of that variant); hard bound $3 (its cap then) |
| Mixed repository | $1.84 |
| **Recorded** | **$19.89** |

- **Left:** $4.56 on the estimate, or $2.11 at x6's hard bound.
- **This experiment's hard limit:** $3.50.
  - On the estimate, the decision stays within $25, at no more than $23.94.
  - At x6's hard bound, it could reach $26.39.
- I proceed on the estimate and report the gap.

## Amendment before any run (2026-12-21)

No job has started: `C:\KlyntRuns\nx-0` and `nx-1` have no logs. Two things changed after this registration (20:47), both before any run, and they take effect with the owner's go for these runs:

- **Hidden cases.** `HiddenSeededQuantity.cs` sends 1, 37 and 100 instead of one request for 7 (changed 21:47). It now has 8 cases, not 6. The requirement is the same (a quantity from 1 to 100 is stored as sent); the check is stronger, because a fixed value stored for every accepted request now fails. Required: all 8 cases ran and passed.
- **Verdict used.** The grader reports a strict `pass` beside `preregistered`. This experiment decides on `preregistered`, which holds exactly the required outcomes above: hidden cases, a complete run, own tests, static placement. The entity-rule test and the mutant check are reported, not required.

The registration's pointer to "Grader changes after the review" in `mixed-repo.md` names a section that was never written. The grader changes are in `grader-changes.md`.

## Results (2026-12-22)

Run after the owner's go. Both folders were rebuilt from commit 508d64e first, so the agents read the committed Klynt; they differ only in the rules file and the random secrets ID that each project build gets. I also read the changed source files of all six runs, and every verdict matched.

| Variant | Required outcomes | Doc text reached | Cancelled rule | Cost |
| --- | --- | --- | --- | --- |
| N0, skill only | **2 of 3** | 2 of 3 | the entity in x2 and x3, the handler in x1 | $1.54 |
| N1, plus the rules file | **3 of 3** | 3 of 3 | the entity in all three | $1.47 |

**Verdict under the rule: inconclusive.** N0 is neither 3 of 3 nor at most 1 of 3. There are no extra runs, and the universal skill does not change.

- **N0 x1 failed on placement.** Its handler checks the cancelled status and sets the quantity, and `Order` has no method for it: gap G1 in `known-gaps.md`. All its other required outcomes passed.
- **It is also the only run that never saw the doc.** The skill gives Klynt's folder, but the agent looked for `docs/` beside the installed skill and got "File does not exist". It then searched the folder above its project, which the lock refuses, and went on without the doc. Outside the evaluation that search might have found it, so the harness may have contributed.
- **With nothing to copy, agents go to the doc:** all 6 tried to open it. On the weak project, none of the 15 runs with skill text only did.
- **N1:** the scoped rule loaded before the first API edit in 3 of 3.
- **Mutants:** killed in all six, by the agents' own tests.

Spend: $3.01 of $3.50. The decision stands at $22.90 recorded, plus the unknown cost of the stopped x6 attempt: $1.55 left of $25 on the estimate, or $0.90 over at its hard bound.
