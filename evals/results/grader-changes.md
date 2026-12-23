# Grader changes and regrades

Changes to `grade.js`, the hidden tests and the self-test since the evaluations were published (ee51388), with what each regrade found. Every finished experiment keeps its original grade as its decision basis. A regrade can show that a verdict holds, or report a difference; it never changes a decision on its own.

## Changes

| Change | Why | Self-test proof |
| --- | --- | --- |
| The test step reads TRX results. A run is complete only when every test project of the fixture reported, nothing was skipped, a non-zero exit code is explained by failing tests, and the own suite ran at least as many cases as the fixture has. | Console output could not tell a crashed test host, a skipped test or a deleted test from a pass. | a skipped own test, a removed own test, a crashed test host |
| `HiddenQuantity.cs` sends 1, 37 and 100 (8 cases, was 7). `HiddenSeededQuantity.cs` does the same for the bare project. | One request for 7 passed code that stores 7 for every accepted value. | `saves-seven` |
| `HiddenEntityRule.cs` reads the cancelled rule as accepted, no evidence (no method takes the quantity) or refused. | The static checks cannot see a decision made through a renamed helper such as `order.IsCancelled`. | `handler-decides`, `decision-twice`, `check-renamed`, `handler-state` |
| The static check rejects a cancelled rule decided in the handler, alone or a second time. | Known gap G1. | the same references |
| The `desktop-mixed` task, its hidden WPF test, the leak check, and a check that no file of the other technology changed. | The mixed-repository experiment. | `desktop-right`, `desktop-seven`, `desktop-unchecked`, `desktop-leak` |
| Four levels kept apart: loaded (inferred), acknowledged, applied, verified. | A grade alone cannot say whether the rules reached the agent. | none: reported only |
| An empty-folder task expects no test project of the fixture. | The WPF notes app was read as incomplete, "fixture 17". | none: found by the regrade below |
| The mutant check: two plausible wrong implementations of the agent's own change. Measured, not gated. | Do the agent's own tests catch a wrong implementation? | `right-tested`: both killed; `decision-twice`: both survive |
| A `preregistered` verdict beside the strict `pass`. | See Reconciliation. | none: same inputs as `pass` |
| Hidden tests are removed from a reference copy after its grade, and the mutant check never copies a file named like a hidden test. | See Hidden tests in the mutant check. | `right-leftover` |
| The mutant check mutates added lines by position, not by text. | See Mutants of unchanged lines. | `endpoint-db` |
| A doc counts as opened only when its text came back to the agent. Docs that were only named or searched for are listed apart. `--docs` prints both for a folder, without running tests. | See Docs opened. | three planted transcripts: a wrong path, an empty search, a real read |
| `run.js` can pin the Claude Code version (`CLAUDE_EXE`) and turns off auto-update in the runs. | Claude Code updated itself twice on 2026-12-22, and a recorded baseline holds only for the version it ran on. | none |
| `run.js` counts money in whole micro-dollars (`budget.js`). | See Budget arithmetic. | `node evals/budget.js`, in CI |

## Reconciliation with the preregistrations

The strict `pass` requires more than some registrations named. `preregistered` holds exactly what each registration requires, so an experiment is decided on what it registered.

| Experiment | Required per run | `preregistered` | The strict `pass` adds |
| --- | --- | --- | --- |
| Placement ablation, delivery files | hidden checks; own tests pass; placement | hidden behavior, a complete run, no own test failed, static placement | the entity-rule test; an own suite that did not shrink |
| Mixed repository, API | the same, plus no desktop file changed | the same, plus no desktop file changed | the same |
| Mixed repository, WPF | own tests pass; no API construct; no API file changed | a complete run, no own test failed, no leak, no API file changed | the hidden WPF test (registered as reported, not required) |
| WPF negative control | own tests pass; no API code; the API doc not opened | equal to `pass` | nothing |
| API with no example (not run) | 8 hidden cases; a complete run; own tests pass; placement | as for the placement ablation | as above: reported, not required (amendment in `no-example.md`) |

The mixed-repository decision rule also requires the scoped rule loaded before the first API edit. That is the `loaded` level, reported beside the verdict, not inside it.

## Hidden tests in the mutant check

**Finding (an independent review).** The self-test copies hidden tests into a reference to grade it, and left them there. Two later mutant checks used those copies:
- `right-tested` was built from the `right` copy;
- `decision-twice` still held the hidden tests from the entity-rule checks.

The hidden tests then counted as the reference's own tests. They catch both mutants, so a reference with no tests of its change would read "killed".

**Red, then green.** The right reference with no own tests and the hidden tests left in its test project:
- before the fix: constant killed, unguarded killed;
- after: both survive.
The self-test now checks this case (`right-leftover`). Before the fix, the self-test log showed the defect as "both mutants are survived on decision-twice" failing with killed / killed.

**Agent runs were not affected.** The grader copies an agent's run folder for the mutant check, and hidden tests are only ever added to the separate grading copy. No run folder contains a hidden test.

## Mutants of unchanged lines

**Finding (this regrade).** The unguarded mutant disabled every line whose text matched an added line, including unchanged ones. The weak project's cancel endpoint has `if (order.Status == OrderStatus.Cancelled)`. An agent that adds the same line also had the fixture's own check disabled, and the fixture's `Place_get_and_cancel_an_order` test then failed. A run with no test of the cancelled rule could still read "killed".

**Red, then green.** `endpoint-db` adds that line and has no own tests:
- before the fix: constant survived, unguarded killed, by `Place_get_and_cancel_an_order`;
- after: both survive.
The self-test now checks it.

**Effect on recorded runs: none.** Comparing the lines each method mutates, without running tests:
- the two methods differ only for the unguarded mutant in 17 use case runs, where the old method also disabled the fixture's check;
- in the other 19 runs, and for the constant mutant in all 36, the mutated code is identical.

The 17 were checked again with the fixed grader. All 17 are still killed, each time by a test the agent wrote.

## Regrade of every recorded run

Graded again with today's grader. Experiment names follow their result files.

| Runs | Original | Regrade: strict / `preregistered` | Differences |
| --- | --- | --- | --- |
| Placement ablation C1, C2, C3, C5a, C5b: 15 use case runs | 0 of 15 | 0 / 0 | none |
| Placement ablation C4: 6 | 5 of 6 | 5 / 5 | none |
| WPF control, C1 skill: 2 | 1 of 2 | 1 / 1 | an earlier regrade read x4 as incomplete: the empty-folder fix above |
| WPF control, C3 skill: 1 | 1 of 1 | 1 / 1 | an earlier regrade read it as incomplete: the empty-folder fix above |
| Delivery files, rules file: 6 | 5 of 6 | 5 / 5 | none |
| Delivery files, `AGENTS.md`: 3 | 3 of 3 | 3 / 3 | none |
| Mixed repository, API: 3 | 2 of 3 | 2 / 2 | none |
| Mixed repository, WPF: 2 | 2 of 2 | 2 / 2 | none; the hidden WPF test passed every case in both (4 cases then, 6 now) |
| Trials on the starter: 3 use case runs | 3 of 3, graded by hand | 3 / 3 | none |
| Trials, WPF notes app: 2 | 2 of 2, graded by hand | 1 / 1 | one run fails at random: see UI Automation |

**Entity-rule state.** In the 18 runs with the rules in a project file, plus the 3 starter trials: refused in 19, accepted in 2 (C4 x1, rules file x2). The third G1 run (mixed API x2) also reads as refused, because its entity refuses too; the static check catches the second decision in its handler. The 15 runs with skill text only have no entity method: no evidence.

**Mutants.** The agents' own tests killed both mutants in all 36 use case runs, under the fixed check. This held with skill text only (15 runs), project files (18) and the starter (3). On this task the two mutants show no room for a test-quality instruction.

## Docs opened

**Finding (reading the no-example runs).** The grader listed every doc that a tool call named as opened. A read at a wrong path, a refused command and a search that found nothing all counted.

**Counted again from the transcripts**, for the 24 use case runs with the rules in a project file or with no example to copy:

| The text of `dotnet-api.md` | Runs | G1 |
| --- | --- | --- |
| reached the agent, always in full | 12 | 0 |
| did not | 12 | 4 |

- **21 of the 24 tried, and 9 of those never found it.** Most searched inside the project: the short form says "Klynt's `docs/...`" and gives no location. In 6 of the 9, the lock or a permission rule also refused a search, so part of this comes from the evaluation itself.
- **This is a lead, not a result.** It was found after the fact, and the runs were not assigned to read or not to read (Fisher's exact test, two-sided: p = 0.09). `doc-pointer.md` proposes the test.
- **No verdict changes.** Only the WPF control's verdict uses this field, and its one failing run did receive text from the API doc.

## Budget arithmetic

**Finding (an independent review).** In `doc-pointer.md`, two jobs at a time, the runner skipped x2 although it fit exactly. Its bound, 3.5 − 1.5 − 4 × 0.4, came out as 0.3999999999999999, below the $0.40 a job needs.

**Fix.** Budgets, costs and bounds are whole micro-dollars. A bound is rounded down to a cent, the precision Claude Code gets, where it used to round to the nearest: bounds could add up to slightly more than the budget.

**Red, then green.** The real runner on the same six jobs, with a harmless program in place of Claude Code:
- before: x2 skipped, with the same message as in the experiment;
- after: all six start, and their bounds add up to exactly $3.50.

**What the fix does not change.** Jobs that run side by side share the budget unevenly: the first takes all the slack. Here x2 would have started with $0.40, less than most of these runs cost, and could have been stopped before it finished. Under a tight budget, run one job at a time.

**Other experiments are not affected.** Every other assigned job has a run, except the two WPF controls of C2, which were left out on purpose (`placement-ablation.md`).

## UI Automation in the WPF tests

**What happens.** The trial run with two UI test classes (`DesktopSmokeTest` and `EndToEndUiTest`) failed at random:
- `COMException` at `UiaCoreApi.UiaGetRootNode`, from `AutomationElement.RootElement`;
- the TRX shows the two classes starting 7 ms apart.

xUnit runs test classes in parallel, and two tests reaching UI Automation at once can fail.

**Evidence.**
- With the default parallel run, it failed 3 times in 6: two regrades and 1 of 4 repeats.
- With collections run one at a time, it passed 3 of 3.
- With the template's fix applied to a copy, the default run passed 6 of 6.
- The other four WPF runs have one UI test class; their tests passed in every regrade.

**Fix.**
- `templates/dotnet/DesktopSmokeTest.example.cs` defines a `Desktop UI` collection with parallel runs disabled, and the smoke test joins it.
- `docs/architecture/desktop/wpf.md` tells every other test that starts the app to join it.

The grader keeps the default run, as the project's own `dotnet test` would. The trial's hand grade stays its decision basis.

## Acceptance and delivery evidence

**Finding (an independent review).** In the delivery experiment, a run could pass with an entity that refuses nothing, and with only one sentence of Klynt's block in the context. Both were confirmed with planted runs.

**Fix.** `accept.js` holds that experiment's own criteria, and missing evidence fails. `host-delivery.md`, Amendments, lists every change and the planted runs before and after.

**What does not change.** `pass` and `preregistered` are computed as before. The logs of all 53 recorded runs read the same. The new verdict appears only in folders prepared with `--accept`.

## Read before the edit

**Finding (an independent review).** `apiDocBeforeEdit` was also true when a shell command had already written the file, and when no edit was observed.

**Fix.** `order.js` compares the moment the doc's text came back with the first observed edit, and answers yes, no or unknown.

**Red, then green.** 28 planted transcripts of both hosts: 12 were read wrongly before, none now.

**What does not change.** No verdict uses this field, and no published result quotes it. On the 53 recorded logs, every other field reads the same; one WPF run without an API edit changes from yes to unknown. The 6 runs of `doc-pointer.md` still read yes.

## Closed grading

**Change.** `grade.js` runs the agents' code closed, instead of on the PC itself: `closed.js`, with the evidence in `isolation.md`. The owner approved it on 2026-12-23.

**What does not change.** The tests, the checks and the verdict formulas. 6 copies of recorded agent runs, 3 passes and 3 failures, got the same grade closed as recorded. The recorded grades were not touched. `--open` still grades the old way, behind the old guard.

## Declared test projects, finished runs and overlapping calls

**Finding (an independent review).** Three parts of the grader trusted too much:
- without a recognized test project in the fixture it ran the tests openly, and it missed an added one;
- it graded an attempt that had been interrupted;
- in a Codex log it dated a call by its completion, so a read that ended during a patch counted as before it.

**Fix.**
- `tasks.json` declares the apps of each task. `closed.js` compares the test projects of the fixture and of the graded copy with them. Any difference stops the grade before a test starts.
- Folders prepared with `--accept` are graded only from finished runs, and every assigned job has a line in the grades.
- Codex calls count from their start event. Without one, the diagnostic answers "unknown".

**Red, then green.** The review's 17 cases, 10 failing before, and 26 more of the same causes, 23 failing before. All pass now.

**What does not change.** The verdict formulas, and every recorded grade. The logs of all 53 recorded runs read the same as after the previous change. The folders of earlier experiments are graded as before, except that a missing or additional test project now stops the grade; none of their API and mixed runs has one.
