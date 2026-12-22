# A pointer that says where the doc is

Preregistered 2026-12-22, before any run, and approved by the owner the same day in place of the wording test in `g1-wording.md`. Sonnet 5 at medium effort, Claude Code 2.1.353 (pinned with `CLAUDE_EXE`), headless runs confined to their own folders. Graded by the grader in `grader-changes.md`.

**Question.** The short form ends with "More .NET placement rules: Klynt's `docs/architecture/backend/dotnet-api.md`". In the 18 runs with the rules in a project file, that doc's text reached the agent in 7. Does the agent reach it when the line also says where Klynt lives?

**The one change.** The last line of the tested rules file (`candidates/g1/rules-file-pointer.md`):

| Today | Variant |
| --- | --- |
| "More .NET placement rules: Klynt's `docs/architecture/backend/dotnet-api.md`, Where code goes." | "More .NET placement rules: `docs/architecture/backend/dotnet-api.md`, Where code goes, in Klynt's folder (`KLYNT_ROOT`, default `C:\Klynt Domain`)." |

The skill already names Klynt's folder this way, so the line works on any machine. In the runs, the default folder is replaced by the run's Klynt copy, as `run.js` does for the skill.

**Project and runs.** 6 runs of `usecase` in `C:\KlyntRuns\g1-p`: a copy of the rules-file folder of `delivery-files.md`, with only that line changed. The baseline is that folder's 6 runs (doc reached in 3), and the 18 project-file runs (7).

## Outcomes

**Primary:** the text of `dotnet-api.md` reached the agent (`grade.js --docs`).
- In the recorded runs, 9 agents looked for the doc and missed it. In 6 of those, the evaluation refused a search outside the project. On a real machine such a search may find Klynt, so the gain there can be smaller than the gain measured here.

**Also required:** `preregistered`, as in `delivery-files.md`.

**Reported:** G1, the entity-rule test, the mutant check, tokens and cost.

## Decision rule

- **Supported:** the doc is reached in 6 of 6. At the baseline rates this happens by chance in under 2% of cases (3 of 6) or under 1% (7 of 18).
- **Not supported:** reached in 4 or fewer.
- **Rejected:** `preregistered` fails in 2 or more runs.
- **Anything else is inconclusive,** with no extra runs.
- **G1 decides nothing here.** At its recorded rate (3 in 18), 6 runs without it happen by chance a third of the time. If the doc is reached and G1 still appears, the wording test in `g1-wording.md` is worth its cost.
- **Nothing becomes the standard on this result:** the owner decides after the report.

## Budget

$3.50 as a hard limit, about $2.90 expected (R1's runs averaged $0.48), from the $25 cap approved for G1 on 2026-12-22.

## Results

Not run.
