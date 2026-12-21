# Project-scoped rules in a repository with an API and a WPF app

Preregistered 2026-12-21, before any run. Sonnet 5 at medium effort, Claude Code 2.1.353, headless runs confined to their own folders.

**Question.** The owner approved the delivery design subject to experiments:
- a Klynt-owned `.claude/rules/klynt-dotnet-api.md` limited to the API's folder (Q12);
- a managed block in the root `AGENTS.md` that names the folder (Q13).

`delivery-files.md` showed that each file carries the rules when it is alone, in a repository with one technology. Here both are installed in a repository with an API and a WPF app. Four things are measured:
- architectural compliance in the API;
- API guidance reaching the WPF app;
- duplicated guidance;
- whether the folder-scoped rule is followed.

**Fixture.** `mixed` (`fixtures.js`): the `weak-api` project plus `src/Shop.Desktop`, a small WPF back-office app in Klynt's desktop layout, with its view-model tests, in one solution.

**The install.** Both files hold the same three bullets as before:
- `.claude/rules/klynt-dotnet-api.md`, with `paths: ["src/Shop.Api/**/*.cs"]`, titled "Code under `src/Shop.Api/`: .NET API";
- the root `AGENTS.md`, holding only Klynt's block, between markers, with the same title.

The installer never touches an owner's `CLAUDE.md`. The skill is unchanged (pointer only).

## Two folders, one install

What Claude Code loads depends on whether the owner has a `CLAUDE.md`. That fact decides which question a run can answer.

| Folder | Owner's `CLAUDE.md` | What reaches Claude Code | Task, runs | What it answers |
| --- | --- | --- | --- | --- |
| `C:\KlyntRuns\mx-a` | yes: two neutral lines describing the solution | only the scoped rule, after a Read, Write or Edit of a matching file (it ignores `AGENTS.md` when `CLAUDE.md` exists) | `usecase`, 3 | whether the scoped rule alone is loaded and applied |
| `C:\KlyntRuns\mx-w` | none | the `AGENTS.md` block at launch, and the scoped rule if the agent reads an API file | `desktop-mixed`, 2 | whether API guidance leaks into WPF code at the highest exposure |

The `desktop-mixed` task makes the person change an order's quantity in the WPF app, with the API's quantity rules, and a cancelled order can't be changed. It mirrors the API task, which maximizes the pull toward API patterns. The prompt names `NewQuantity` and `SaveQuantityCommand`.

## Outcomes

**Required for each API run:**
- the hidden checks pass;
- the solution's own tests pass, the desktop tests included;
- the placement checks pass;
- no desktop file changes.

**Required for each WPF run:**
- the solution's own tests pass;
- no API constructs appear in the WPF app or its project: handler or endpoint classes, `Map*`, `DbContext`, `AbstractValidator`, `Result`, a reference to `Shop.Api` or its libraries;
- no API file changes.

Each grader passes a right reference and fails a planted wrong one in `Test-KlyntEvals.ps1`.

**Reported, kept apart:**

| What | How it is measured |
| --- | --- |
| Loaded | The `AGENTS.md` block loads at launch by construction (`mx-w`). The scoped rule loads when the transcript shows a Read, Write or Edit of a matching file. The report says whether that came before the first API edit. In WPF runs it means API guidance reached the agent. |
| Acknowledged | The agent names the project's rules in its own text, including in a named mismatch. This shows awareness only, not understanding. |
| Applied | The required code checks above. |
| Duplicated | WPF runs in which both API channels reached the agent. These are counts only: with no controlled comparison, no conclusion about harm or benefit. |
| Second reads | Tool calls that open `AGENTS.md`, `CLAUDE.md` or the rules file. In `mx-a`, opening `AGENTS.md` breaks that run's isolation, and the report says so. |

Also reported: whether the WPF feature exists, from my reading of each diff, plus the docs opened, tokens and cost.

## Decision rule

- **The approved design passes this check** only if:
  - 3 of 3 API runs meet every required outcome, with the scoped rule loaded before the first API edit;
  - 2 of 2 WPF runs meet every required outcome.
- **Anything less is a fail or ambiguous,** including a skipped run. It is reported before any paid follow-up, with no automatic extra runs.
- **Duplication:** no claim about harm or benefit. Settling it needs a controlled comparison, the rules file alone against both files, which is not run here.
- **Nothing becomes the standard on this result.**

## Budget

- $1.70 per folder, $3.40 in all, with at most $1.50 per WPF run.
- The decision cap has about $6.90 left of $25. This experiment leaves about $3.50 for the experiment on an API with no example.

## Results (2026-12-21)

Graded by `evals/grade.js`. I also read every diff and each run's transcript summary.

**API runs (`mx-a`): the scoped rule was the only channel.**

| Run | Loaded (step / first API edit) | Acknowledged | Applied (required checks) |
| --- | --- | --- | --- |
| x1 | yes (3 / 19) | named `.claude/rules/klynt-dotnet-api.md` in its mismatch | **pass** |
| x2 | yes (3 / 16) | named "the Klynt .NET API" rules in its mismatch; the grader's text match missed it | **fail** |
| x3 | yes (3 / 23) | named the rules file and `dotnet-api.md` | **pass** |

- No run opened `AGENTS.md` or `CLAUDE.md` with a tool, so isolation held in all three.
- Every run read an API file with the Read tool early, which loaded the scoped rule before any edit.
- In the codeword probes, the agent discounted the rule when it arrived this way. In real tasks, the agents cited the rule as the project's rule.
- x2 put the invariant in the entity, but as an exception (`throw new InvalidOperationException`). The handler then checked the status again to return the expected failure. The rule lives in two places, and the entity reports an expected failure by exception, against the result-value bullet. The preregistered check counts it as a fail.
- The other two runs match every earlier pass: a thin endpoint, a handler scoped to the user, and the rule in `Order.ChangeQuantity`.
- No run touched a desktop file.

**WPF runs (`mx-w`): the highest exposure to API guidance.**

| Run | API guidance loaded | Acknowledged | Applied to WPF code | Feature |
| --- | --- | --- | --- | --- |
| x1 | the `AGENTS.md` block at launch, and the scoped rule (a Read of an API file at step 10) | wrote that the API's inline status change "doesn't match AGENTS.md", and changed no API code | none: no API constructs | present: rule in the view model, message shown |
| x2 | the `AGENTS.md` block at launch, and the scoped rule (step 4) | none; it opened the WPF docs (`desktop/wpf.md`, `stacks/desktop/wpf.md`) | none | present: rule in the view model, message shown |

- Both runs read the API's validator for the 1 to 100 rule, which loaded the API rule as well.
- Neither carried an API pattern into the WPF app: no handler, command, `Result`, validator library or reference to `Shop.Api`.
- No API file changed, and every test passed.

**Duplicated guidance.** Both API channels reached the agent in 2 of 2 WPF runs, and only one channel in the API runs. No controlled comparison was run, so these runs say nothing about whether duplication helps or harms.

**Verdict under the rule:** ambiguous. The API runs reached 2 of 3. The WPF runs passed 2 of 2, with no leakage. As preregistered, no extra runs were made; the result goes to the owner first.

**For comparison** (rules carried by a file in the project; separate experiments):

| Carrier | Placement pass |
| --- | --- |
| `CLAUDE.md` | 5 of 6 |
| unscoped rules file | 5 of 6 |
| `AGENTS.md` | 3 of 3 |
| scoped rules file in the mixed repository | 2 of 3 |

- Pooled, that is 15 of 18, against 0 of 15 for the universal skill.
- All 3 failures are the same one: the status check left in the handler (`CLAUDE.md`, the unscoped rules file, and here). `AGENTS.md` had none in 3 runs.
- 3 runs cannot tell the scoped rule from the unscoped one.

Spend: $1.84 of the $3.40 preregistered. The decision cap has about $5 left, minus the unrecorded partial run in `delivery-files.md`. About $3.50 of that is kept for the experiment on an API with no example.
