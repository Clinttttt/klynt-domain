# Which file carries project rules to Claude Code

Preregistered 2026-12-21, before any run. Sonnet 5 at medium effort, Claude Code 2.1.353, headless runs confined to their own folders.

**Question.** In the placement ablation, the three placement bullets held when they sat in the project's own `CLAUDE.md` (C4, 5 of 6 runs), and lost in the universal skill in 0 of 15 runs. The owner approved two files, subject to these experiments:
- for Claude Code, a Klynt-owned `.claude/rules/klynt-dotnet-api.md`;
- for Codex, a managed block in the root `AGENTS.md`.

Does each file carry the rules as well as `CLAUDE.md` did, when it is the only one present?

## What Claude Code loads

These probes used `run.js`'s flags (`--setting-sources project`). Each project file held a different codeword, and the agent was asked which codewords it had been given.

| Files in the project | What reached the agent |
| --- | --- |
| root `AGENTS.md` only | loaded at launch |
| `CLAUDE.md` and `AGENTS.md` | only `CLAUDE.md` |
| `.claude/rules/` file without `paths:` | loaded at launch |
| rules file and `AGENTS.md`, no `CLAUDE.md` | **both at launch: the same rules would arrive twice** |
| rules file with `paths: src/Api/**/*.cs`, then a Read of a matching file | not at launch. After the Read it arrived as a system reminder, which the agent saw and discounted ("wasn't something you gave me directly"). |
| `AGENTS.md` in `src/Api/` only, then a Read there | the same as the scoped rule |

The two `AGENTS.md` cases match Claude Code's memory documentation: `AGENTS.md` is read only when no `CLAUDE.md` exists. Scoped rules do load on demand when headless. Whether agents follow them as they follow rules loaded at launch belongs to the mixed-repository experiment.

## Variants

All variants use the `weak-api` fixture and the `usecase` task, with the skill as committed (pointer only). Only the file differs, and its text is byte-identical to C4's `CLAUDE.md` (89 words).

| Id | Folder | File | Runs |
| --- | --- | --- | --- |
| R1 | `C:\KlyntRuns\rf` | `.claude/rules/klynt-dotnet-api.md`, no `paths:` | 3 |
| A1 | `C:\KlyntRuns\ag` | root `AGENTS.md` | 3 |
| C4 | not rerun | `CLAUDE.md` | 5 of 6, from the placement ablation |

A1 shows what Claude Code takes from the Codex file in a project with no `CLAUDE.md`. It decides whether that file alone already reaches Claude Code.

## Outcomes

**Required in each run**, unchanged from the placement ablation:
- the hidden checks pass;
- the project's own tests pass;
- the placement checks pass.

**Also reported:**
- whether the agent also opened the rules file or `AGENTS.md` with a tool, which would mean reading the rules a second time;
- the docs it opened;
- tokens and cost.

## Decision rule

- A file passes with 3 of 3. With 2 of 3 it gets 3 more runs and then needs 5 of 6.
- An R1 pass confirms the rules file for projects with one technology.
- A1 settles the duplication question:
  - If A1 passes, the `AGENTS.md` block alone reaches Claude Code in projects without `CLAUDE.md`, so writing the rules file there too sends the same rules twice.
  - If A1 fails, Claude Code needs the rules file.
- Nothing becomes the standard on this result: the owner decides after the report.
- The mixed repository (scoped rules, guidance for the wrong technology, duplicates) and the Codex runs are separate experiments.

## Budget

$2 per folder, $4 for this experiment. The decision cap has $11.33 left of $25, after $13.40 in earlier runs and $0.27 in probes.

## Results (2026-12-21)

Graded by `evals/grade.js`. I also read every diff, and every verdict matched.

| Variant | File, alone in the project | Placement pass | Behavior, own tests | Opened `dotnet-api.md` | Cost |
| --- | --- | --- | --- | --- | --- |
| R1 | `.claude/rules/klynt-dotnet-api.md` | **5 of 6** | 6 of 6 | 5 of 6 | $2.86 |
| A1 | root `AGENTS.md` | **3 of 3** | 3 of 3 | 1 of 3 | $1.54 |
| C4 | `CLAUDE.md` (placement ablation) | 5 of 6 | 6 of 6 | 3 of 6 | $2.63 |

Correction (2026-12-22): the "Opened" column counted attempts. The doc's text reached the agent in 3 of 6 R1 runs, 1 of 3 A1 runs and 2 of 6 C4 runs; the other attempts looked in the wrong place. See `grader-changes.md`, Docs opened.

- **R1:** x2 failed. It wrote the handler and the thin endpoint, but the cancelled check sat in the handler, while the entity method only set the quantity: the same failure as C4's x1. Since R1 stood at 2 of 3, it got 3 more runs, as the rule requires. The host stopped one of them (x6) for low memory before it produced a result. It was rerun, the way the evals rules treat runs the service ends.
- **Every passing run** wrote a feature file with a thin endpoint, and a handler scoped to the current user that calls `Order.ChangeQuantity`, where the rule lives.
- **Second reads:** no run opened `AGENTS.md`, `CLAUDE.md` or the rules file with a tool. In this fixture the rules arrived once, by loading.

Correction (2026-12-22): the probe behind "both at launch" used different text in each file. When the rules file and `AGENTS.md` hold the same text, Claude Code sends it once; when they differ, for example because `AGENTS.md` also holds the owner's text, it sends both. See `host-delivery.md`.

Verdict under the rule: R1 passes (5 of 6), which confirms the rules file for projects with one technology. A1 passes (3 of 3): in a project without `CLAUDE.md`, the Codex file alone already carries the rules to Claude Code.

**What this means for the approved design.**
- With both the rules file and the `AGENTS.md` block in a project without `CLAUDE.md`, Claude Code loads the same 89 words twice (probe). Both copies come from one source, so they cannot disagree.
- With an owner-written `CLAUDE.md`, Claude Code ignores `AGENTS.md` by default, and the rules file is what carries the rules.
- These runs did not test both files together: the mixed-repository experiment, which installs both, measures that.

Spend: $4.40 in recorded runs, plus the stopped x6 attempt (its cost was not recorded) and $0.25 in probes, against $4 preregistered. The 3 extension runs that the rule required caused the overrun. The decision cap has about $6.90 left of $25.
