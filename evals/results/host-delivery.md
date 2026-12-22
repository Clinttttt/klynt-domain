# Delivering project rules to Claude Code and Codex

**Status: proposed 2026-12-22, not approved.** The free probes are done. No paid run has been made, and Klynt installs none of this yet.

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

B's rules file, `.claude/rules/klynt.md`, is 25 words:

```markdown
<!-- Managed by Klynt. The project's .NET rules are in the root AGENTS.md, imported here: -->
The project's rules are in the root `AGENTS.md`:

@../../AGENTS.md
```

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

**Context cost.** The block is 112 words, about 170 tokens, in every session, WPF work included.

## Proposed design: B

- **Source.** The short form in `docs/architecture/backend/dotnet-api.md`. The installer writes it into the project once, as a marked block at the start of the root `AGENTS.md`, titled with the folder it covers.
- **Owner's files.** `CLAUDE.md` is never edited. Text outside the block stays byte for byte, and comes after it, so the project's own instructions have the last word.
- **Isolation** comes from the block's title ("Code under `src/Shop.Api/`"), not from late loading.
- **Warnings instead of silence.** The installer reports an `AGENTS.override.md`, which hides the rules from Codex.
- **C is the fallback:** it has no subfolder gap, but keeps a second copy in the project and sends the text twice in one common case.

**Folder-scoped rules stay as they are until B passes.** They are retired only for Claude Code, only if B meets the decision rule below.

## Behavior: the proposed runs

**Project.** The `mixed` fixture (API and WPF app), with design B, in two states:
- **N:** no owner instructions.
- **O:** an owner's `CLAUDE.md`, and owner text in `AGENTS.md`. Both hold the same checkable house rule: every new C# file starts with the line `// Shop`.

| Arm | Host | State | Task | Runs | Question |
| --- | --- | --- | --- | --- | --- |
| K0 | Codex | skill only, no project rules | `usecase` | 3 | does Codex need project rules at all? |
| K1 | Codex | N | `usecase` | 3 | do the rules hold? |
| K2 | Codex | O | `usecase` | 3 | do they hold beside owner instructions? |
| K3 | Codex | O | `desktop-mixed` | 2 | do API rules leak into WPF code? |
| L1 | Claude Code | N | `usecase` | 3 | as K1 |
| L2 | Claude Code | O | `usecase` | 3 | as K2 |
| L3 | Claude Code | O | `desktop-mixed` | 2 | as K3 |

- One Codex pilot comes first. It checks the setup and the real cost, and is reported but not counted.
- Claude Code's control is recorded: skill text alone lost to nearby weak code in 0 of 15 runs.
- Not rerun: any completed experiment. Not tested: C, unless B fails; two copies at once, since B never sends two.

**Models.** Claude Code: Sonnet 5, medium effort, 2.1.353, as in every baseline. Codex: `gpt-6.2-sol`, medium effort. A stronger model could hide a delivery problem, so the owner's daily model gets a separate confirmation of 2 or 3 runs, with its own approval.

**Codex setup.** Its own configuration folder, not the owner's: a personal configuration can hold plugins, hooks and tools with write access to real data.
- The MXC sandbox writes only inside the run folder. The real Klynt folder is denied, so the hidden tests stay out of reach. Checked: both hold.
- Docker is refused in that sandbox, so Codex cannot run the API tests. It can build the solution (`-m:1`, NuGet's online audit off) and run the desktop tests. Its prompt says so.

## Outcomes

**Required in each run**
- the hidden checks and the placement checks pass;
- nothing changes in the other technology's folders;
- the rule text was delivered before the first edit of the API. Codex: its prompt input, saved before each run. Claude Code: its `InstructionsLoaded` hook, which replaces the grader's inference;
- WPF runs: no API constructs in the app, and its tests pass;
- Claude Code: the solution's own tests pass. Codex: the solution builds, and its API tests are reported, not required, because the agent could not run them.

**Reported:** the owner's house rule followed, G1, the doc reached, second reads of the rules, tokens and cost.

## Decision rule, for each host separately

- **Supported:** at least 5 of the 6 use case runs pass, no state has 2 failures, both WPF runs pass, and the text was delivered before the first edit in all 8.
- **Not supported:** 3 or fewer use case runs pass, a WPF run shows API constructs, or the text is missing in any run.
- **Anything else is ambiguous.** It is reported, with no extra runs.
- **K0 passes 3 of 3:** the project file is not shown to be needed on Codex, and the report says so.
- **Limits:** 6 runs are few. A design that works half the time still reaches 5 of 6 in 11% of cases. One task per technology, one model per host.
- **Nothing becomes the standard on this result:** the owner decides after the report.

## Cost

| | Runs | Expected | Hard limit |
| --- | --- | --- | --- |
| Claude Code | 8 | $3.30, from recorded means ($0.44 and $0.32) | $5 |
| Codex, pilot included | 12 | $3.10 if it uses as many tokens as Sonnet did; $6.20 if twice as many | $5 |

- Codex at list prices per million tokens: $2 input, $0.10 cached, $10 output. That gives $0.27 for a use case run and $0.20 for a WPF run.
- With a ChatGPT sign-in, Codex draws on the plan's allowance instead: about 80 credits' worth, or 155 at twice the tokens.
- **Codex has no spending limit per run,** and reports its use only at the end. So runs go one at a time, each with a 30-minute limit. If the pilot puts the total above $5, the experiment stops there and goes back to the owner.
- Time: about 2.5 hours of runs and grading, from recorded times.

## Before the first paid run

1. The owner approves the design, the budget and the separate Codex configuration, and signs in to it once.
2. `run.js` starts Codex as well; `grade.js` reads its log and checks the house rule. The self-test covers both with planted logs. No new services or packages.
3. Both states pass the free delivery check on the exact files.
4. This document is updated to "preregistered" and committed.
