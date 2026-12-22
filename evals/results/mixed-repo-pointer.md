# The mixed repository with a pointer that says where the doc is

Preregistered 2026-12-22, before any run, and approved by the owner. Sonnet 5 at medium effort, Claude Code 2.1.353 (pinned with `CLAUDE_EXE`), headless runs confined to their own folders. Graded by the grader in `grader-changes.md`.

**Question.** In `mixed-repo.md`, the API runs with only the scoped rules file passed 2 of 3, which was ambiguous. The failing run showed gap G1 and never looked for `dotnet-api.md`. `doc-pointer.md` then found that agents reach that doc when the rules file says where Klynt's folder is. Does the scoped rules file pass in the mixed repository with that line?

**The one change.** The last line of the scoped rules file, as tested in `doc-pointer.md` (`candidates/g1/scoped-pointer.md`). In the runs, the default folder is replaced by the run's Klynt copy.

**Project and runs.** 3 runs of `usecase` in `C:\KlyntRuns\mx-p`: a copy of the API folder of `mixed-repo.md` (its Klynt tree, its project, the owner's `CLAUDE.md`), with only that line changed. The baseline is that folder's 3 runs: 2 passed, and 1 got the doc's text. Its other two agents never tried to open the doc, unlike most in the single-technology runs.

## Outcomes

**Required for each run,** as in `mixed-repo.md`:
- `preregistered`: the hidden checks pass, the solution's own tests pass, the desktop tests included, the placement checks pass, and no desktop file changes;
- the scoped rule loaded before the first API edit.

**Also required:** the text of `dotnet-api.md` reached the agent (`grade.js --docs`).

**Reported:** G1, the entity-rule test, the mutant check, acknowledged, tokens and cost.

## Decision rule

- **Confirmed:** all 3 runs meet every outcome.
  - At the baseline rate (1 in 3), all three reach the doc by chance in about 4% of cases.
  - Passing 3 of 3 says less: at the recorded rate for project files (15 in 18), it happens by chance in 58% of cases.
- **Not confirmed:** 2 or more runs miss an outcome.
- **Anything else is ambiguous.** It is reported, with no extra runs.
- **The verdict in `mixed-repo.md` stays as recorded.**
- **Not tested here:** a WPF task with the new line. The scoped rule also loads in WPF runs that open an API file, and a pointer that is easier to follow could lead them to the API doc.
- **Nothing becomes the standard on this result:** the owner decides after the report.

## Budget

$2 as a hard limit, one job at a time, about $1.20 expected (the baseline averaged $0.40). It comes from the $25 cap approved for G1, of which $3.00 is spent.

## Results

Pending.
