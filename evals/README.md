# Evaluations

Experiments on Klynt's own instructions: does a change to the skill or a doc change what agents do? The deterministic parts run in CI. Agent runs cost money and are run by hand, under a budget.

| File | Role |
| --- | --- |
| `Test-KlyntEvals.ps1` | Self-test, in CI. The fixture builds, and the graders pass the right reference and fail each wrong one. The hidden test runs only with Docker's Linux containers. |
| `fixtures.js` | Builds a project from the starter of one fixed commit (`STARTER` in the file), so new results stay comparable with the recorded ones. `starter-api` has good examples and architecture tests. `weak-api` has Orders written with `AppDbContext` inline, no architecture tests and no Klynt lint. `bare-api` is `weak-api` with no use case left to copy. `mixed` adds a WPF app to `weak-api`. |
| `prepare.js` | Sets up one experiment folder: a Klynt copy with an optional variant skill, the fixture, and the job list. With `--stop first-file`, each run ends at the first file it writes: enough to see whether a guide arrived in time, for about $0.30. The copy leaves out `evals/`, so agents never see the hidden tests or the references. |
| `run.js` | Runs the jobs headless at medium effort, stopping at `BUDGET`: Claude Code with Sonnet 5, confined by `lock.js`, or Codex in its own OS sandbox. Interrupted attempts are no result, but count against the budget, after a restart too. No model starts until a free rehearsal shows the delivery that `accept.json` registers. |
| `run-check.js` | Checks `run.js` itself, with a fake model: budgets over limits, kills and restarts, how a session can end, unknown costs, and wrong delivery setups. |
| `grade-check.js` | Checks how `grade.js` keeps its record, with a fake test run: one second grade when the first was incomplete, and no grade overwritten. Also that it judges only finished runs with the declared test projects. |
| `hosts.js` | What differs between the two: the Codex configuration and sandbox, its log format and its price. Also removes credentials from every agent's environment, and finds databases of other projects. |
| `accept.js` | The pass criteria of `results/host-delivery.md`, for folders prepared with `--accept`. Missing evidence fails. The verdicts of earlier experiments do not use it. |
| `order.js` | Whether a doc's text came back in time. Before the first API edit: yes, no, or unknown; no verdict uses it. Before the first file, in a run that stops there: this decides the run. |
| `delivery.js` | What each installed host really sends to its model at launch, for a project with and without owner instructions. Free: no model runs. |
| `standin.js` | A local stand-in for both model APIs. With its address in `EVAL_STANDIN_URL`, `run.js` rehearses a whole run with scripted tool calls. |
| `grade.js` | Grades behavior (hidden tests), the project's own suite (complete runs only: every test project reported, nothing skipped, the exit code explained), placement (static checks and the entity-rule test) and leaks between technologies. Reports `preregistered`, the outcomes the experiments registered, beside the strict `pass`, and whether the agent's own tests catch two wrong versions of its change (measured, not gated). Keeps four levels apart: loaded (inferred), acknowledged, applied, verified. Lists the docs each agent opened, what Klynt's text cost over the whole run, repeated reads, corrective work, cost and tokens. |
| `closed.js` | Where the graded tests run: API tests on a closed Docker network with their own PostgreSQL, WPF tests in Codex's Windows sandbox without a network. It checks both each time the grader starts, and what cannot run closed is not graded. |
| `web.js` | Judges a whole `web` run on a copy: its browser tests pass against the real API and fail once the order route is gone. They run on the PC itself, so it refuses while another project's database is listening. |
| `budget.js` | The runner's budget arithmetic, in whole micro-dollars, with its own checks. |
| `tasks.json` | Task prompts: `usecase` changes an order's quantity; `usecase-bare` does it as the API's first endpoint; `desktop-mixed` does it in the WPF app of the mixed project; `desktop` builds a WPF notes app from an empty folder; `web` builds the first screen of a web app beside the API; `api-new` builds an API from an empty folder. `grade.js` grades the last two only when they stop at their first file. |
| `candidates/` | Texts under test: skill variants, and the delivery files of `results/host-delivery.md`. |
| `hidden/`, `references/` | The hidden tests and the reference solutions the self-test grades. The export and reference cases wait for a trial (`results/engineering-judgment.md`); `grade.js` does not judge runs of them yet. |
| `results/` | One file per experiment: its preregistration, then its results. `isolation.md` compares ways to keep runs away from other projects' databases. Grader changes and regrades go in their own file; `known-gaps.md` lists open gaps. |

## Run an experiment

1. Write the preregistration in `results/<name>.md` before any run:
   - the question;
   - variants that differ only in the text under test;
   - tasks and runs per variant;
   - the required outcomes;
   - the decision rule;
   - the budget.
2. Make one folder per variant, outside your home folder:
   `node evals/prepare.js C:\KlyntRuns\<name>-a --fixture weak-api --jobs usecase:3 --accept <criteria.json> --skill <variant SKILL.md> [--file <source>=CLAUDE.md]`.
   The criteria say what Klynt's block must deliver (`candidates/delivery/accept-n.json`), or that the folder is a control without one (`accept-control.json`).
3. Run it: `$env:BUDGET = '5'; node evals/run.js C:\KlyntRuns\<name>-a`. To compare with recorded runs, set `CLAUDE_EXE` to the Claude Code version they used. Run it again after a usage-limit stop; finished jobs are kept. Under a tight budget, keep it to one job at a time: jobs side by side share the budget unevenly.
   - Codex: add `--host codex` in step 2, and sign in once to its separate configuration: `$env:CODEX_HOME = 'C:\KlyntRuns\codex-home'; codex login`. It has no spending limit per run, so its jobs go one at a time.
   - Claude Code runs do not start while another project's database is listening on this computer.
4. Grade it: `node evals/grade.js C:\KlyntRuns\<name>-a`. The tests run closed, so other projects' databases can stay up. The `desktop` task and `--open` run on the PC itself, and then the grader refuses while one is listening. Read every diff the grader passes or fails before you rely on the grade.
5. Add the results under the preregistration, failed runs included.

## Rules

- Same model, effort, prompt and fixture in every variant. Name folders neutrally: no "eval" or "test" in anything the agent sees.
- Judge adherence from diffs and transcripts, never from the agent's report.
- Every assigned run counts. An attempt that the service ended (usage limit, lost sign-in, server error) or that vanished is run again and is no result, but its cost counts.
- Each experiment states its budget: by default $5 per experiment and $25 per decision. `run.js` stops starting jobs at the cap. That is no billing limit: a running session can end above its bound. Count each job at its upper bound, the task's `cap`, before you start it, and keep an unknown cost visible as unknown.
- Before a new grader decides anything, it must pass a right reference and fail a planted wrong one in `Test-KlyntEvals.ps1`.

Needs Windows, Claude Code at `%USERPROFILE%\.local\bin\claude.exe`, Codex for its own runs, Node, the .NET 11 SDK, and Docker with Linux containers.

## Hidden tests

Their C# has no comments, because they are copied into projects whose architecture tests refuse one.

| Test | What it does |
| --- | --- |
| `HiddenQuantity` | Accepts any reasonable status for each case, 400 included when the anti-forgery check answers first. What matters is that the rule holds and the stored quantity is right. The values vary and include the boundaries, so a constant stored for every accepted value fails. |
| `HiddenSeededQuantity` | The same cases for `usecase-bare`, whose project has no endpoint to place or read orders. It writes them to the database through EF, so any setters or constructors the agent chose still work. |
| `HiddenEntityRule` | Tries every public `Order` method with one `int` parameter on a cancelled order. Refused: both tests pass; an exception counts as refusing. Accepted: the second fails. No evidence: the first fails, because there is no such method, and the static checks judge alone. It cannot see a decision made twice; the static checks catch that. |
| `HiddenDesktopQuantity` | Drives `OrdersViewModel` through the names the task gave: `Selected`, `NewQuantity`, `SaveQuantityCommand`. A refusal may disable the command or leave it enabled. Either way the file keeps its orders and a text property of the view model says why; a reason only in XAML fails here, so read the diff. |
| `HiddenOrderExport` | Places 137 orders, more than the usual page sizes, so a silent limit fails. |
| `HiddenOrderReference` | Holds two competing requests at the same point: the `orders` table refuses writes until both wait, so a check made before the insert has already passed twice. |

The wrong references are named after their mistake: `desktop-leak` applies the API's placement rules to the desktop app, `desktop-unchecked` has the names the task asked for but no rules, and the `-seven` ones store every accepted value as 7. `right-tested` holds tests that catch both mutants.
