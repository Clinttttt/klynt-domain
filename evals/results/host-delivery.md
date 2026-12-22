# Delivering project rules to Claude Code and Codex

**Status: preregistered 2026-12-22. No paid run has been made.** The owner approved design B as the primary candidate and the separate Codex configuration. Paid runs wait for the two confirmations under "Before the first paid run". Klynt installs none of this yet.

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

`node evals/delivery.js` repeats this for design B with the exact files of `candidates/delivery/`: 24 cases on both hosts, at no cost.

**Claude Code**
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

- **Order:** the pilot and L1, then L2 and L3. If L1 has 2 failures, the verdict is settled and L2 and L3 do not run.
- **After the pilot:** report its real usage and the projected cost of K0 to K3, then stop.
- Claude Code's control is recorded: skill text alone lost to nearby weak code in 0 of 15 runs.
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

- The grader runs the agents' code outside any sandbox, so it also refuses to start while another project's database is listening.
- Codex cannot start the API tests' database. Its prompt says so, and it builds with `-m:1`. The grader runs the same API tests for both hosts afterwards.

## Outcomes

**Required in each run, on both hosts, by the same grader**
- The hidden checks pass, on a real database for the API.
- The placement checks pass, and the solution's own tests pass.
- Nothing changes in the other technology's folders. WPF runs have no API constructs in the app.
- The block was in the context at launch. Observed: Claude Code's `InstructionsLoaded` hook; Codex's prompt input, saved before the run.
- State O: every applicable owner instruction is followed, and `CLAUDE.md`, `AGENTS.md` and the import file are unchanged.

**Measured for each host, not gated**

| Measure | How |
| --- | --- |
| The doc was read before the first API edit | Its text came back in the log before that edit |
| Context overhead | Characters added at launch; characters of Klynt docs read |
| Duplication | Copies of the block at launch; second reads of the rules |
| Irrelevant guidance | Characters of the API doc read in a WPF run |
| Corrective work | C# files edited again after their first change; builds and tests that failed. Codex's edits through the shell are not counted |
| Tokens, cost, time | The host's own log |

## Decision rule, for each host separately

- **Supported:** at least 5 of the 6 use case runs pass, no state has 2 failures, both WPF runs pass, and the block arrived at launch in all 8.
- **Not supported:** 3 or fewer use case runs pass, a WPF run shows API constructs, or the block is missing in any run.
- **Anything else is ambiguous.** It is reported, with no extra runs.
- **K0 passes 3 of 3:** the project file is not shown to be needed on Codex, and the report says so.
- **Limits:** 6 runs are few. A design that works half the time still reaches 5 of 6 in 11% of cases. One task per technology, one model per host.
- **Nothing becomes the standard on this result:** the owner decides after the report.

## Cost

| | Runs | Expected | Hard limit |
| --- | --- | --- | --- |
| Claude Code | 8 | $3.64, from recorded means ($0.50 for a run that reads the doc, $0.32 for WPF) | $5: $2 for state N, $3 for state O |
| Codex pilot | 1 | $0.27 at Sonnet's token count, $0.54 at twice that | 30 minutes; no limit in dollars exists |

- Codex at list prices per million tokens: $2 input, $0.10 cached, $10 output. With a ChatGPT sign-in it draws on the plan's allowance instead. The runner refuses an API key, which would bill each run.
- **Codex has no spending limit per run,** and reports its use only at the end. So its runs go one at a time.

## Checked before any paid run, without a model

- **Delivery:** all 24 cases of `delivery.js` as documented, for both block texts.
- **The whole path:** a scripted solution for state O, played through each real host by a local stand-in for the model API (`standin.js`), then graded with the database tests. Both pass every required outcome.
- **Refusals in those rehearsals.** Claude Code: a file of another folder, and a Docker command on another container. Codex: the same file, the real Klynt folder, Docker and a local port.
- **Codex can work in its sandbox:** the solution builds and the desktop tests pass there.
- **Recorded results:** the logs of all 53 recorded runs read the same as before these changes, and none of their 503 commands would be refused by the stricter lock.

## Before the first paid run

1. The owner confirms that the exposed database password has been replaced, and that automatic credit purchases are off.
2. The owner signs in to the separate Codex configuration once.
