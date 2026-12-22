# The cancelled rule: wording that gives the decision to the entity

Preregistered 2026-12-22, before any run of this experiment and before any result of `no-example.md`. Sonnet 5 at medium effort, Claude Code 2.1.353, headless runs confined to their own folders. Graded by the grader in `grader-changes.md`.

**Question.** Gap G1 (`known-gaps.md`): in 3 of 18 runs with the rules in a project file, the handler decided the cancelled rule. Does it stop when the short form says that the entity decides and returns the broken rule, and the handler passes that result on?

**The one change.** Two bullets of the short form. Everything else in the rules file stays as tested.

| Bullet | Today | Variant |
| --- | --- | --- |
| Handler | "... calls entity methods, saves, returns expected failures as a result value." | "... calls entity methods and passes on the result they return, saves only on success; not found is its own result value." |
| Entity | "holds the invariants; its state changes only through its methods (`order.Cancel(now)`)." | "holds and decides its invariants: a method that can refuse returns the broken rule as a result value (`order.Cancel(now)` returns `OrderErrors.AlreadyCancelled`), and its state changes only through its methods." |

## Project, chosen by a rule fixed now

The no-example experiment's N1 arm (the bare project, the scoped rules file) runs first. Its result picks the project:

- **N1 shows G1 in 2 or 3 of its 3 runs: the bare project.**
  - Folder `C:\KlyntRuns\g1-b`, task `usecase-bare`.
  - Built like N1 (today's Klynt tree, the same `CLAUDE.md`), with `candidates/g1/klynt-dotnet-api.md` as `.claude/rules/klynt-dotnet-api.md`: N1's scoped file with the two bullets changed.
  - Baseline: N1's 3 runs.
- **Otherwise: the weak project.**
  - Folder `C:\KlyntRuns\g1-w`, task `usecase`.
  - A copy of the delivery experiment's rules-file folder: its Klynt tree and its project, unchanged, with `candidates/g1/rules-file-variant.md` in place of `.claude/rules/klynt-dotnet-api.md`.
  - Baseline: that folder's 6 runs (1 with G1), and the 18 project-file runs (3 with G1).

The weak project's baseline is larger. The bare project is chosen only if G1 is frequent there, which makes a change easier to see.

**Runs:** 10 of the variant. No baseline runs: the recorded runs used the same model, Claude Code version and project.

## Outcomes

**G1 in a run:** the static check finds the cancelled status tested outside `Domain/`, or the entity-rule test reads "accepted".

**Required for each run:**
- `preregistered`: all 8 hidden cases ran and passed, a complete test run, the own tests pass, the static placement checks pass;
- the entity-rule test reads "refused".

**Reported, kept apart:** loaded (inferred), acknowledged, applied; the mutant check; the docs opened; tokens and cost.

## Decision rule

- **The wording is supported:** 10 of 10 meet every required outcome.
  - Even at the baseline rate (3 in 18), 0 G1 runs in 10 would happen by chance about 16% of the time, so the report calls this support, not proof.
- **The wording does not fix G1:** G1 in 2 or more runs.
- **The wording is rejected:** any other required outcome fails in 2 or more runs, whatever G1 does.
- **Anything else is inconclusive.** It is reported, with no extra runs.
- **Nothing becomes the standard on this result:** the owner decides after the report. The universal skill does not change for G1.

## Budget

A new decision, approved by the owner on 2026-12-22: $25 cap, of which this experiment may spend $5.
- **$5 for the folder, as a hard limit.**
- `run.js` bounds each job by the budget left after the jobs still to start are reserved at $0.40, the task's typical cost, and never more than $3; the first bound is $1.40. (Corrected 2026-12-22, before any run: it said $0.45, $1 and $0.95, the values of `usecase-bare`.)
- A job that the budget skips is reported as skipped. A run stopped at its bound counts.

## On hold before any run (2026-12-22)

- **The project is chosen.** N1 showed G1 in 0 of 3 runs, so the rule above picks the weak project. `C:\KlyntRuns\g1-w` is prepared; no job has started.
- **The version is pinned.** Claude Code has since updated itself past 2.1.353. A kept copy of that version runs through `CLAUDE_EXE`, so the recorded baseline still applies.
- **Why it waits.** In the recorded runs, G1 appeared only when the agent never saw `dotnet-api.md` (`known-gaps.md`). If a findable pointer fixes that, this wording may not be needed, and 10 runs could not prove its effect anyway.

## Results

Not run.
