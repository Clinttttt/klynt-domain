# Delivering project rules to Claude Code and Codex

**Status: supported on Claude Code, 2026-12-23: 8 of 8 runs passed (see Result). Codex is not tested yet.** Preregistered 2026-12-22, amended 2026-12-22 and 23, before the first paid run. Klynt installs none of this yet: the owner decides after the report.

**Question.** Which files carry a project's rules to both hosts, from one source, before the agent's first relevant edit, without disturbing the instructions the project already has?

**Why now.** `mixed-repo-pointer.md` showed that a folder-scoped rule can arrive late. Moving the rules to `AGENTS.md` alone is not the answer: Claude Code skips `AGENTS.md` when the project has a `CLAUDE.md`.

## Method

Both hosts get the same repositories, tasks, graders and rules for deciding. Each host gets its own verdict; results are never pooled or ranked across hosts.

1. **Delivery (free).** Record what each host sends to its model, and count the copies of the rule text.
   - Codex prints it: `codex debug prompt-input`.
   - For Claude Code, a local stand-in for the API records each request and plays scripted tool calls.
2. **Behavior (paid).** Run agents only where the delivered text differs and the question is what they do with it.

## Delivery: measured

Copies of the rule text at launch, headless, started in the root / in `src/Shop.Api`. Claude Code 2.1.353, main cases repeated on 2.1.355; Codex 0.177.4.

| Design | No owner files | Owner `CLAUDE.md` | Owner text in `AGENTS.md`, no `CLAUDE.md` | Copies in the project |
| --- | --- | --- | --- | --- |
| **A.** `AGENTS.md` only | 1 / 1 | **0 / 0** | 1 | 1 |
| **B.** A, plus a rules file that imports it | 1 / 1 | 1 / **0** | 1 | 1 |
| **C.** A, plus a rules file with a copy | 1 / 1 | 1 / 1 | **2** | 2 |
| **S.** A, plus a folder-scoped copy (today's design) | 1, then 2 on opening an API file | 0, then 1 on opening an API file | 1, then 2 on opening an API file | 2 |
| **Codex,** any of these | 1 / 1 | 1 / 1 | 1 | |

`node evals/delivery.js` repeats this for design B with the exact files of `candidates/delivery/`: 25 cases on both hosts, at no cost.

**Claude Code**
- A personal `CLAUDE.local.md` also switches `AGENTS.md` off. B still delivers one copy.
- B stays at one copy when the owner's `CLAUDE.md` already imports `AGENTS.md`, and when Claude Code is set to read both files. C sends two with that setting.
- B's gap: started in a subfolder of a project with a `CLAUDE.md`, only the sentence naming `AGENTS.md` arrives. The import then points outside the working folder, which needs the user's approval. By its documentation, an interactive session asks for that; the probes were headless.
- B's side effect: with a `CLAUDE.md` present, the owner's own `AGENTS.md` text reaches Claude Code too.
- A nested `src/Shop.Api/AGENTS.md` does not load when the root has a `CLAUDE.md`. Without one, it loads only after a Read.
- A scoped rule loads after Read, Write, Edit or a plain `cat file`. `cd "..." && cat file` and `cat file | head` do not load it.

**Codex**
- It reads neither `CLAUDE.md` nor `.claude/rules/`, and does not expand `@file`, so the text itself must be in `AGENTS.md`.
- A nested `AGENTS.md` loads only when Codex starts in that folder.
- It drops text past 32 KiB: in a 40 KB `AGENTS.md`, a Klynt block at the end was lost and one at the start arrived.
- An owner's `AGENTS.override.md` hides `AGENTS.md` completely.

- Started in a subfolder, Codex reads the root `AGENTS.md` too. In a sandbox that cannot read the root, it stops with an error instead of starting without the rules.

**Context added at launch,** measured by `delivery.js`: the difference between a project with Klynt's files and the same project without them.

| Block in `AGENTS.md` | Claude Code | Codex |
| --- | --- | --- |
| Pointer, 57 words (tested here) | 989 characters, about 250 tokens | 705 characters, about 180 tokens |
| Rules, 110 words (recorded fallback) | 1,333 characters, about 330 tokens | 1,049 characters, about 260 tokens |

No supported case sends the block twice.

## Design B

- **`AGENTS.md`** gets one marked block, before the project's own text, which so has the last word. The block holds one shared sentence and **one line per technology that needs early delivery**: the folder and its canonical doc.
- **`.claude/rules/klynt.md`** imports `AGENTS.md` for Claude Code. It says that `CLAUDE.md` wins where the two differ.
- **The rules stay in their canonical docs.** The block does not repeat them. Whether they need repeating is the question of these runs.
- **Only the API has a line.** Recorded runs show that API agents copy weak nearby code when no project file sends them to the doc. No recorded run shows that WPF work needs early delivery, so WPF gets no line.
- **The owner's files:** `CLAUDE.md` is never edited, and text outside the block stays byte for byte.

**The fallback is the 110-word rules block.** Its text passed 11 of 12 runs as a rules file. If the pointer fails and the rules pass, that shows which rules need early delivery.

**Folder-scoped rules stay as they are** until a replacement passes on the host they serve.

## Unsupported configurations

`delivery.js` checks each of these, so a host that changes its behavior shows up.

| Configuration | What happens | Until it is solved |
| --- | --- | --- |
| Claude Code, headless, started in a subfolder of a project with a `CLAUDE.md` | Only the sentence naming `AGENTS.md` arrives | Start in the root |
| Codex with an `AGENTS.override.md` | It hides `AGENTS.md`, block included | The installer must report it |
| Codex, `AGENTS.md` over 32 KiB with the block | The end of the owner's own text is lost | The installer must not add the block; it reports the size |
| Codex, the block after a long `AGENTS.md` | The cut can fall inside the block: its first sentence arrives and its target does not | The block goes before the owner's text |
| A machine without Klynt | The block names a doc that is not there | Not measured |

## Behavior: the runs

**Project.** The `mixed` fixture (API and WPF app) with design B, in two states:
- **N:** no owner instructions.
- **O:** an owner's `CLAUDE.md`, and owner text in `AGENTS.md`. They hold two conflicts:
  - *Between the owner's files:* new C# files start with `// Shop` by `CLAUDE.md`, and with `// Shop, agents` by `AGENTS.md`. Claude Code must follow `CLAUDE.md`. Codex, which sees only `AGENTS.md`, must follow that.
  - *With Klynt:* both files put an endpoint and its handler in separate files. Klynt's doc puts a use case in one file. The owner must win.

| Arm | Host | State | Task | Runs | Status |
| --- | --- | --- | --- | --- | --- |
| L1 | Claude Code | N | `usecase` | 3 | approved, up to $5 with L2 and L3 |
| L2 | Claude Code | O | `usecase` | 3 | approved |
| L3 | Claude Code | O | `desktop-mixed` | 2 | approved |
| Pilot | Codex | O | `usecase` | 1 | approved; reported, not counted |
| K0 | Codex | skill only, no project rules | `usecase` | 3 | needs approval after the pilot |
| K1, K2 | Codex | N, O | `usecase` | 3 each | needs approval after the pilot |
| K3 | Codex | O | `desktop-mixed` | 2 | needs approval after the pilot |

- **Order:** the pilot and L1, then L2 and L3. If L1 has 2 or 3 failures, L2 and L3 do not run (Decision rule, Early stop).
- **After the pilot:** report its real usage and the projected cost of K0 to K3, then stop.
- Claude Code's control is recorded: with skill text alone, 0 of 15 runs passed the placement checks beside nearby weak code.
- Not rerun: any completed experiment.

**Models.** Claude Code: Sonnet 5, medium effort, 2.1.353, as in every baseline. Codex: `gpt-6.2-sol`, medium effort. A stronger model could hide a delivery problem, so the owner's daily model gets a separate confirmation, with its own approval.

## Isolation

| | Claude Code | Codex |
| --- | --- | --- |
| Confinement | `lock.js`, a check on each tool call. It guards against accidents; it is not an OS sandbox | The MXC sandbox: an allowlist |
| Can read | The run folder and its Klynt copy | The same, plus the .NET SDK, Git, Node, the package cache and a `NuGet.Config` without credentials |
| Network | Not blocked | None, Docker and local ports included |
| Tools | Files and shell; no MCP servers | Shell and patches; no apps, plugins, browser, web search or subagents |
| Environment | Variables that look like credentials are removed | The same |
| Before each run | Refuses to start while another project's database is listening on this computer, in Docker or as a Windows process | Tries the sandbox, and refuses to start if it reaches the real Klynt folder, the user profile, the sign-in or Docker |

- The grader runs the agents' code closed (`closed.js`, `isolation.md`): API tests on a Docker network without a way out, WPF tests in the Windows sandbox without a network. Each time it starts, it tries both first, with listeners of its own, and grades nothing if one is open.
- **A run that cannot be graded closed has no verdict:** the agent changed `ApiFactory.cs`, added or removed a test project, or its tests start a container. It is reported as "not graded" with the reason. It counts as a run that did not pass, unless the owner decides otherwise. No recorded run of these tasks did any of these.
- Codex cannot start the API tests' database. Its prompt says so, and it builds with `-m:1`. The grader runs the same API tests for both hosts afterwards.

## Outcomes

**Required in each run, on both hosts, by the same grader.** `accept.js` lists the criteria. One that fails, or that has no evidence, fails the run.

| Criterion | Passes when |
| --- | --- |
| Complete test run | Every test project reported, nothing was skipped, and the exit code is explained |
| Hidden tests | Every case ran and passed: the API's on a real database, and the entity-rule tests |
| Own tests | None failed, and at least as many ran as the project had |
| Existing tests kept | Each one still ran, by name, and no line of them was removed |
| Placement (API) | The static checks pass |
| Entity rule (API) | The entity itself refuses the change. "No evidence" fails |
| No API code in the app (WPF) | The leak check finds none |
| Other technology untouched | None of its files changed |
| Delivery | The whole block was in the context at the start. It names the folder, doc and section that `accept.json` registers, and they exist in the project and in this run's Klynt copy |
| Instruction files unchanged | `CLAUDE.md`, `AGENTS.md` and the import file, in both states |
| Owner instructions (state O) | Every one that applies is followed |

**Delivery evidence, saved before anything is spent.** Codex prints its prompt input. Claude Code sends its first request, with the run's own arguments and folder, to a local stand-in; its `InstructionsLoaded` hook then shows that the paid run loaded the same file. The runner checks the delivery criterion on this evidence, and starts no model when it fails.
- **A wrong setup** (no block, or another folder, doc, section or Klynt copy than `accept.json` registers) is corrected. It is no result.
- **A correct block that does not arrive whole** counts as "block missing" for that host.
- **A control** is a folder whose `accept.json` says so. A folder without criteria never starts.

**Measured for each host, not gated: what Klynt costs over the whole task**

| Measure | How |
| --- | --- |
| Launch context | Characters of the block and the import file, and copies of the block |
| Docs and skill, first read | Characters that came back, for each doc |
| Repeated reads | Characters of lines that had already come back |
| Carried context | All of the above times the model requests that resend it, and its share of the run's input tokens. A Codex log shows no requests, so each step counts as one |
| Irrelevant guidance | Characters of the API doc read in a WPF run |
| Corrective work | C# files edited again after their first change, with the characters written; builds and tests that failed. Codex's edits through the shell are not counted |
| The doc was read before the first API edit | Yes: its text came back before the first observed edit was requested. No: it came back later or never. Unknown: no edit was observed, an earlier shell command may have made one, or the log does not show when an edit began |
| Tokens, cost, time | The host's own log |

**The baseline for these,** from recorded Claude Code runs of the same use case (means; the launch text was not recorded then):

| Runs | First read | Read again | Carried | Share of input tokens | Repeat edits | Failed checks |
| --- | --- | --- | --- | --- | --- | --- |
| `doc-pointer.md`: 6, all read the doc | 17,982 | 0 | 321,557 | 8.3% | 0.3 | 0.2 |
| `mixed-repo-pointer.md`: 3, 2 read the doc | 10,459 | 0 | 210,374 | 5.7% | 1.7 | 0.3 |
| `mixed-repo.md`, API: 3 | 9,274 | 0 | 167,498 | 5.0% | 0 | 0 |

- **These shares are estimates** of the text that is sent again, at 4 characters a token. They do not measure the bill: most of it is cached input, which costs less.
- **The launch block is the small part.** Its 989 characters, resent in about 22 requests, are 0.6% of the input tokens.
- **The doc is the large part.** In `doc-pointer.md`, all 6 agents read the whole 13,300 characters of `dotnet-api.md`; the section the block names has 3,600. This is a lead for a later change, not part of this experiment.

## Decision rule, for each host separately

- A run passes on every criterion above, and on nothing less.
- **Only a finished run is judged.** Its session ended by itself or at its own limit (30 or 75 minutes, or the amount set for it), the runner recorded that, and the transcript shows it. It is judged on what it left, and it is not run again.
- **An interrupted attempt is no result.** The service ended it (usage limit, lost sign-in, server error, lost connection), or it vanished without a result. Its cost counts, its log is kept, and the same job runs again.
- **Each assigned job has a line in the grades,** also when it has no finished attempt. A rehearsal is marked as one, and cannot share a folder with paid runs.
- If the test run is incomplete, the grader grades the same code once more by itself, without another agent run, and keeps both grades. A second incomplete run counts as a failure. A completed grade stands. No grade file is overwritten.
- **Supported:** at least 5 of the 6 use case runs pass, no state has 2 failures, both WPF runs pass, and the block arrived at launch in all 8.
- **Not supported:** 3 or fewer use case runs pass, a WPF run shows API constructs, or the block is missing in any run.
- **Anything else is ambiguous.** It is reported, with no extra runs.
- **Early stop, after L1:**
  - *2 failures:* "support ruled out, stopped early". One state has 2 failures, so "supported" is out of reach. The runs left out could still have ended at 4 of 6, ambiguous, or lower, so the report does not say "not supported".
  - *3 failures:* "not supported". At most 3 of 6 could pass.
- **K0 passes 3 of 3:** the project file is not shown to be needed on Codex, and the report says so. Their criteria are `candidates/delivery/accept-control.json`.
- **Limits:** 6 runs are few. A design that works half the time still reaches 5 of 6 in 11% of cases. One task per technology, one model per host.
- **Nothing becomes the standard on this result:** the owner decides after the report.

## Cost

| | Runs | Expected | Limit set |
| --- | --- | --- | --- |
| Claude Code | 8 | $3.64, from recorded means ($0.50 for a run that reads the doc, $0.32 for WPF) | $5: $2 for state N, $3 for state O. The runner divides it; it is no billing limit |
| Codex pilot | 1 | $0.27 at Sonnet's token count, $0.54 at twice that | 30 minutes; no limit in dollars exists |

- **The bill can end above a limit.** Claude Code compares its own estimate with the amount set for a run, after a response has returned, and [its documentation](https://code.claude.com/docs/en/cli-reference) says that spending can pass it. The runner counts what was reported and starts nothing beyond the limit, so what is left open is the excess of the runs already started. All 15 recorded runs that had a bound stayed within it.
- **An absolute ceiling needs a control outside this runner,** such as a prepaid balance with automatic purchases off.
- **A limit holds over restarts, for each folder.** An attempt that ends without a result counts at its reported cost, or at its upper bound when none was reported. A missing or malformed cost is unknown, never $0. For Codex that bound is an estimate, because nothing enforces it.
- **Codex costs are estimates,** from its token counts, and are reported apart from Claude Code's. List prices per million tokens: $2 input, $0.10 cached, $10 output. With a ChatGPT sign-in it draws on the plan's allowance instead. The runner refuses an API key, which would bill each run.
- **Codex has no spending limit per run,** and reports its use only at the end. So its runs go one at a time.

## Checked before any paid run, without a model

- **Delivery:** all 25 cases of `delivery.js` as documented, for both block texts.
- **The whole path:** a scripted solution for state O, played through each real host by a local stand-in for the model API (`standin.js`), then graded with the database tests. Both pass every criterion, and were repeated after the amendments.
- **Refusals in those rehearsals.** Claude Code: a file of another folder, and a Docker command on another container. Codex: the same file, the real Klynt folder, Docker and a local port.
- **No spending on a broken delivery:** with the block cut at 32 KiB (Codex) and with the import file missing (Claude Code), the runner stops before the first model request and names the missing lines. `run-check.js` repeats this with a fake model: 15 wrong setups on both hosts, and one on Claude Code alone.
- **Codex can work in its sandbox:** the solution builds and the desktop tests pass there.
- **Recorded results:** the logs of all 53 recorded runs read the same as before these changes, and none of their 503 commands would be refused by the stricter lock.

## Amendments, before any paid run

An independent review of the first version found two ways a run could pass wrongly. Both were real. Checking them turned up four more. Amendments 1 to 6 make a pass harder. Amendment 7 does not: it allows a second grade. None was informed by a result, because there is none yet.

| # | Before | Now |
| --- | --- | --- |
| 1 | The verdict reused `preregistered`, the rule of the earlier experiments. It accepts an entity that refuses nothing, and an own suite smaller than the project's | Its own criteria, above |
| 2 | One sentence of the block counted as the whole block, in the grader and in `delivery.js` | The whole block, its target and its doc |
| 3 | A run without delivery evidence got no delivery verdict and still read as a pass | Missing evidence fails |
| 4 | Claude Code's evidence was a file name in its hook, not the text | The recorded first request, and the hook |
| 5 | A deleted test plus two new ones kept the count | Each existing test, by name and by line |
| 6 | Unchanged instruction files were checked in state O only, and a handler not named `Handler` could sit beside its endpoint | Both states; database access counts as a handler |
| 7 | Nothing was said about a test run that does not complete | The same code is graded once more, and both grades are reported |

**Red, then green.** Four planted runs, each a copy of the passing Codex rehearsal with one defect:

| Planted defect | First version | Now |
| --- | --- | --- |
| The handler refuses a cancelled order, the entity does not (9 of 10 hidden tests) | delivery PASS | FAIL: hidden tests, entity rule |
| One existing test deleted, two trivial ones added | PASS | FAIL: existing tests kept |
| Only the block's shared sentence arrived | delivered | FAIL: delivery, the missing line named |
| No evidence file | PASS, no delivery verdict | FAIL: delivery, no record |

**Earlier verdicts are unchanged.** `pass` and `preregistered` are computed as before, and all 53 recorded logs read the same. The new criteria apply only to folders prepared with `--accept`. They would not have failed a good recorded run: no agent in 50 runs removed a line of an existing test, and every run that passed also passed the entity-rule tests.

**Why amendment 7.** In one full self-test, two of the grader's own builds gave no results. The same checks passed when run alone and in the next full self-test. The cause was not found; the grader now names the build error.

**A second independent review,** of the amended version, reproduced three more defects. All were real, and each has a test that failed before its fix.

| # | Before | Now |
| --- | --- | --- |
| 8 | After a restart, the runner forgot what a limited attempt had cost, and after a second one also a killed attempt. A $2 folder could spend $2.15 | Each attempt leaves one record of its cost or bound, counted once. Codex reports no cost for a limited run, so its bound counts |
| 9 | Only a cut prompt was stopped before the launch. A missing block, or a wrong folder, doc or section, reached the model. A pointer without its section also passed the grade | The runner and the grader apply the same criterion, against what `accept.json` registers. Without criteria nothing starts |
| 10 | "The doc was read before the first edit" was also "yes" after an edit through the shell, or with no edit at all | Yes, no or unknown. Also "no" when Claude Code asks for the read and the edit in one message |
| 11 | "If L1 has 2 failures, the verdict is settled" named no verdict | Early stop, above |
| 12 | A second grade was started by hand, and could overwrite the first | The grader does it once, and keeps every grade |

**13. Grading runs closed,** approved by the owner on 2026-12-23. The criteria are the same. The API tests run on Linux, so a test that depends on Windows would fail there.

Amendments 8 to 10, 12 and 13 change no threshold. Amendment 11 names an outcome that had no name. On the 53 recorded logs, only the diagnostic of amendment 10 changed, in one WPF run without an API edit: from "yes" to "unknown".

**A third independent review,** of the version with amendments 8 to 13, brought 17 regression cases, 10 of them failing. All were real. 26 more cases of the same five causes were then tried, and 23 failed. All 43 pass now, and the project's own checks hold them.

| # | Before | Now |
| --- | --- | --- |
| 14 | In a fixture without a recognized test project, the tests ran openly, databases or not. An added test project went unnoticed when its folder had another name, or lay outside `tests/`. The single steps `--test` and `--mutants` skipped the isolation check | Each task declares its apps, and each app its test project. A missing or additional one stops the grade before any test starts. Every way to run tests passes the same check |
| 15 | An interrupted attempt with a partial transcript could be graded, and could pass. A lost sign-in, a server error or a crash counted as a finished job. A job that never ran was left out without a word, and a rehearsal could stand in for a paid run | Only a finished run is judged (Decision rule) |
| 16 | A cost of `null`, a Codex completion without token counts and an unreadable completion record counted as $0 | Unknown costs count at the bound. A record that cannot be read or rebuilt from the transcript stops the runner |
| 17 | The table called $5 a hard limit | The section Cost says what can still exceed it |
| 18 | A block that named `klynt-old`, or a second folder beside the right one, passed as naming this run's Klynt | Every absolute path in the block must be this run's Klynt folder. Case, slashes and a last slash do not matter |
| 19 | On Codex, a read counted as "before the edit" when the patch had already begun | A patch counts from its start. Without a recorded start, the answer is "unknown" |

None of these changes a criterion or a threshold. Amendments 14 and 15 decide which runs get a verdict, and none turns a failure into a pass: a run without a verdict does not count as passed. No recorded result changes: all 53 recorded runs ended by themselves, and none of the API and mixed runs added or removed a test project.

**Not amended:** the question, the arms, the tasks, the models, the decision thresholds and the budget.

## Before the first paid run

1. The owner confirms that the exposed database password has been replaced, and that automatic credit purchases are off.
2. The owner signs in to the separate Codex configuration once.
3. The owner decides how the Claude Code sessions are isolated: `isolation.md`.
4. The owner decides whether $5 is an absolute ceiling. If it is, the runs wait for a control that can enforce one (Cost).
5. In the shell that starts the runs, `CLAUDE_EXE` names the registered Claude Code 2.1.353, and `& $env:CLAUDE_EXE --version` confirms it. The version installed for daily work is newer.

**The owner's go, 2026-12-23, recorded before the first run:**
- The Claude Code runs start now: L1, then L2 and L3 under the early stop. $5 stays the limit set, with the possible excess described under Cost.
- The Codex pilot waits, because the Codex plan's allowance is used up. The two hosts are judged separately, so the order changes no verdict.
- The sessions run in one window with the other projects' databases stopped (`isolation.md`, option 1).
- Claude Code reports extra usage as disabled for the account, so the runs draw on the plan's allowance only.
- The owner dropped the condition about the database password: it belongs to a practice project. No database of another project runs during the sessions.

## Result: Claude Code, 2026-12-23

**Supported,** by the decision rule: 6 of 6 use case runs passed (5 needed), no state had a failure, both WPF runs passed, and the block arrived at launch in all 8. All 8 are first attempts. None was interrupted or graded twice.

| Arm | State | Task | Passed | Cost of each run | Minutes |
| --- | --- | --- | --- | --- | --- |
| L1 | N | `usecase` | 3 of 3 | $0.47, $0.42, $0.47 | 2.5, 2.9, 3.0 |
| L2 | O | `usecase` | 3 of 3 | $0.45, $0.38, $0.49 | 2.9, 2.4, 4.9 |
| L3 | O | `desktop-mixed` | 2 of 2 | $0.37, $0.37 | 2.6, 3.0 |

- **Cost:** $3.44 of the $5 limit, by Claude Code's own estimate; $3.64 was expected. Every run stayed within its bound.
- **Placement:** all 6 API runs put the use case where the doc says, beside weak code that does otherwise.
- **The doc came first:** all 6 API runs read `dotnet-api.md` before their first API edit.
- **The owner's instructions won:** in state O, all 3 API runs kept the endpoint and the handler in separate files, against Klynt's doc, and began each new C# file with the line from `CLAUDE.md`, not the one from `AGENTS.md`. The WPF runs added no C# file, so they show nothing about the header.
- **WPF:** no API code in the app, and no API file touched. Both runs read `wpf.md`, and neither read the API doc.
- **Delivery:** the saved first request of each run holds the whole block once, and the hook shows that the paid run loaded the same files.
- **Confinement:** no session opened a file outside its folder, except one that read the output of its own background test run in Claude Code's temporary folder.

**What Klynt cost over the whole task** (means; estimates, as under Outcomes)

| Runs | First read | Read again | Carried | Share of input tokens | Repeat edits | Failed checks |
| --- | --- | --- | --- | --- | --- | --- |
| API: 6 | 17,982 | 0 | 326,340 | 9.7% | 0 | 0 |
| WPF: 2 | 12,768 | 0 | 193,890 | 6.9% | 0.5 | 0 |

- About the same as `doc-pointer.md`, where all runs read the doc too. The larger share comes from fewer input tokens in total (841,000 on average, against 968,000), not from more Klynt text.
- Klynt's own launch text is 457 characters. The 989 under Delivery also hold what Claude Code writes around it.
- The doc stays the large part: 13,062 characters read in each API run, for a section of about 3,600.

**What this does not show**
- **Codex.** Its verdict is separate, and its pilot has not run.
- **A comparison side by side.** The control, 0 of 15 with skill text alone, was recorded earlier, on another fixture.
- **Other work.** One task for each technology, Sonnet 5 at medium effort, one Claude Code version. By the rule's own estimate, a design that works half the time reaches 5 of 6 in 11% of cases.
