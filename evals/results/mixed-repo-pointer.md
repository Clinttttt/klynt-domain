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

## Results (2026-12-22)

| Run | `preregistered` | Scoped rule loaded before the first API edit (step / edit) | Doc text reached | G1 | Cost |
| --- | --- | --- | --- | --- | --- |
| x1 | pass | yes (3 / 25) | **no** | no | $0.36 |
| x2 | pass | yes (3 / 16) | yes | no | $0.39 |
| x3 | pass | **no** (6 / 6) | yes | no | $0.56 |

**Verdict under the rule: not confirmed.** Two of the three runs miss an outcome, each a different one. No extra runs were made.

I read all three solutions. The code is right in each: the entity refuses a cancelled order, the handler is scoped to the user and passes the entity's result on, and no desktop file changed. The entity-rule test reads "refused" in all three, and the agents' own tests kill both mutants. What missed is how the guidance arrived.

- **x1 had the path and did not use it.** The rule was in its context from step 3. At step 11 it searched the project and the whole disk for `dotnet-api.md` in one command. The evaluation refused that command, and the agent did not try again. Its report cites the doc, whose text it never saw.
- **x3 read the API files with `cd "..." && ... cat`.** That command did not load the scoped rule, so the rule came only with its first edit, which added the request and its validator to the weak endpoint file. The agent then opened the doc, looked at the `Accounts` module, wrote a feature file and took the first edit back. It was the most expensive run.

**What this says about the scoped rule.** It depends on how the agent opens a matching file. The Read tool loads it, and so does a plain `cat file`; a `cat` after `cd "..." &&` does not (probes in `host-delivery.md`). All three baseline runs used Read first; one of these three did not. Replaying the tool calls of all six runs against a local stand-in for the API confirmed when each rule arrived. A file loaded at launch does not have this gap.

**With `doc-pointer.md`** (pooled after the fact, so a lead and not a test):

| | Runs | Doc text reached | `preregistered` | G1 |
| --- | --- | --- | --- | --- |
| Today's line, same two folders | 9 | 4 | 7 | 2 |
| The line with Klynt's folder | 9 | 8 | 9 | 0 |

At the recorded rate for project files (15 in 18), 9 passes in a row happen by chance in 19% of cases.

Mean cost: $0.44 a run, against $0.40 in the baseline. Spend: $1.31 of $2, which brings G1 to $4.31 of its $25.
