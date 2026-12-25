# Trust model

> Confidence comes from structure and evidence, not from how confident a report sounds.

## The pyramid

Adapted from Lauren Tan's (poteto) trust pyramid for agent-written code. Invest most at the bottom and least at the top. Two lines from the talk carry the idea: "the codebase is the biggest prompt", and when you correct an agent, make the correction a deterministic check instead of another line in your rules.

| Layer (widest first) | Mechanism | Klynt home |
| --- | --- | --- |
| 1. The codebase | clear structure and good examples; agents copy what they see, anti-patterns included | [Code structure](../architecture/code-structure.md) |
| 2. Static checks | types, nullable analysis, analyzers, architecture tests, database constraints | [Enforcement](../verification/checks.md) |
| 3. Behavioral verification | unit, integration, end-to-end, runtime and formal checks | [.NET](../stacks/backend/dotnet.md), Testing |
| 4. Prose | rules and skills, kept thin, for what no check can express | the Klynt skill |
| 5. Human judgment | product intent, accepted risk, release decisions | the project owner (Klynt's addition) |

## The ladder

How much an agent may do alone in a project. Each project records its level in `.klynt/verification.md`.

| Level | Agent does alone | Owner does | Earned when |
| --- | --- | --- | --- |
| 1. Watched | writes code | checks everything | the starting point |
| 2. Tested | builds and tests its work | runs the app | one command checks everything and fails on a planted mistake |
| 3. Sees | runs the app, reads logs and data | judges the evidence | a fresh agent fixes a planted bug with before/after proof |
| 4. Guarded | works inside checks that block repeat mistakes | reads the risky parts | every planted mistake is blocked |
| 5. Delegated | delivers a change a second agent has checked | samples and merges | about 10 changes in a row need no correction |

- A bug that gets past the checks drops the project one level and goes into `.klynt/mistakes.md`.
- Sign-in, money, data deletion, migrations, packages (as Ask first in the [Klynt skill](../../skill/engineering-judgment/SKILL.md), section 5, defines them), the checks themselves and releases wait for the owner at every level. A check enforces this, not prose: ask rules in the project's `.claude/settings.json` make Claude Code stop and ask before matching edits and commands, in every permission mode. Like any permission rule, they stop accidents, not a determined workaround. For Codex, `.codex/config.toml` makes the same paths read-only, so an edit there asks, and `.codex/rules/` names the commands. It takes no wildcards, so each file is listed by name. Codex loads both only in a project it trusts. In the Codex app, choose **Custom (config.toml)**: **Ask for approval** and **Approve for me** replace the project's permissions with the app's own, which leave those paths open, and **Full access** asks nothing. The .NET starter ships both gates. No live app session has proven the one for Codex yet, so try one gated edit before relying on it.

## Nobody watching

In a run nobody watches (`claude -p`), an ask rule has no one to ask and denies. Keep the rules; move the approval to the merge:

- The agent works on its own branch, in its own folder. A `PermissionRequest` hook supplied by the run approves its gated steps and records them. A `PreToolUse` allow cannot: ask and deny rules still apply after it.
- The run starts only from a branch with no uncommitted or unpushed work, so nothing but the agent's change reaches its pull request.
- Always refused: the gate's own files, the project's checks (`test-before.ps1`, banned symbols, build settings, `.editorconfig`, CI, architecture tests), database commands, removing migrations, packages from another feed, edits and package changes outside the run's folder, any `dotnet` command with `..` in it, pushing and merging. A commit that changes the gate or a check is not pushed, whatever route the edit took.
- Not refused: another `dotnet` command with a full path outside the folder (`dotnet new -o C:/other`), and whatever the project's own code does when the agent runs or tests it.
- The agents run signed out of GitHub: no git credential helper and an empty `gh` configuration. The run pushes after them. This stops accidents and prompt injection, not hostile code, which can still read the credentials Windows stores for the owner.
- Before the push, a second agent reviews the commit. It has no edit tools and no approval hook, so anything its allow list does not name is refused. It reruns the checks, marks each claim in the report PASS, FAIL or NOT RUN, and its review ends the pull request, which opens as a draft unless the review's last line is `Verdict: merge`.
- The run ends in a pull request listing every changed file that matches an ask rule, taken from the diff, and every step the hook approved. The owner's merge is the approval.
- With one GitHub account the agent and the owner look the same to GitHub; the run's deny rules keep the agent from pushing or merging. A separate account for the agent, with branch protection, makes GitHub enforce it.

The .NET starter's `agent.ps1` (with `-Delivery`) does this.

## Evidence status

| Status | Meaning |
| --- | --- |
| PASS | the check ran and showed the expected result |
| FAIL | the check ran and showed a mismatch |
| NOT RUN | the check did not run; says nothing about correctness |
| BLOCKED | a named dependency or restriction prevented the check |
| NOT APPLICABLE | the check does not cover this change (give the reason) |

- Name every substitute (mock, stub, in-memory provider) and limit the claim to what actually ran.
- A failing test is fixed or reported as failing; weakening or skipping it to get green is fabrication.
- Report failures unrelated to the change separately from regressions.

## Correction loop

Every agent mistake gets one row in the project's `.klynt/mistakes.md`: date, mistake, times seen, guard. Review it at each release. When a mistake is seen twice:

1. Find the cause: a bad example in the codebase, a missing check, or an unclear rule.
2. Add the cheapest guard, lowest layer first: fix the example, then add a check, then a test, and only then one line of prose.
3. Prove the guard: it fails on the bad case and passes on the good one.
4. Keep project-specific rules in the project; promote to Klynt only what holds across projects.
5. Delete Klynt guidance that no longer prevents a real failure.
