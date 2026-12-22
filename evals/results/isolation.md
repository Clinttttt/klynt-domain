# Isolating the evaluations from other projects' databases

**Status: assessed 2026-12-22 and 23, not adopted.** Today's safeguards stay in force. The owner decides.

**Question.** How can the evaluations run regularly without stopping the databases of other projects on the same computer?

**Today.** Claude Code runs and grading refuse to start while such a database is listening. That is safe, but it stops unrelated work. Codex runs are not affected: their sandbox has no network.

## What was tried

Every probe used containers and listeners made for it. No project database was contacted or stopped.

| Boundary | Its own database | Other containers and the PC's ports | Internet | Docker |
| --- | --- | --- | --- | --- |
| Windows sandbox (MXC), network off | no | refused | refused | refused |
| Windows sandbox (MXC), internet on | – | **reached** | reached | refused |
| Docker, default network (control) | – | **reached** | reached | not given |
| Docker, internal network | reached | refused | refused | not given |

- **Claude Code cannot run in the Windows sandbox.** It needs the internet, which opens the PC's ports too, and Git Bash does not start there.
- **Claude Code's own sandbox** does not run on native Windows, only in WSL2, macOS and Linux ([documentation](https://code.claude.com/docs/en/sandbox-environments)).

## Grading: a closed network works

**The API tests** ran in the .NET SDK container on an internal Docker network, beside their own PostgreSQL. The package cache was mounted read-only, and Docker was not available inside.
- The rehearsal's right solution: 29 of 29 tests pass, as on Windows. Four added tests confirm that agent code there reaches no other container, no internet and no Docker.
- A planted wrong solution: the same single failure as on Windows, the entity-rule test.
- 1.5 to 1.9 minutes a run, with other projects' databases running.
- One line of the test project's `ApiFactory.cs` is replaced in the grading copy, so the tests take that database instead of starting one. No agent in 50 recorded runs changed this file. If one does, the grade must stop, not guess.

**The WPF tests** need Windows, but no network and no database. The project's own ones already pass in the Windows sandbox with its network off.

## Claude Code sessions: three options

| Option | Protection | Cost |
| --- | --- | --- |
| **1. Keep the guard, and run in one window** | Complete for databases while they are stopped | Databases stopped for about 35 minutes for the 8 approved runs, from recorded times |
| **2. Claude Code in a Linux container,** with a default-deny firewall | An OS boundary, always on | A sign-in token inside the container; no WPF tests; a new baseline, because the recorded runs are from Windows |
| **3. WSL2 with Claude Code's own sandbox** | An OS boundary for shell commands | As 2, plus a .NET setup in WSL2 |

Loosening the guard instead, for example to a check of ports and connection strings, is not proposed: test code that an agent writes runs outside every check.

## Recommendation

1. **Adopt closed-network grading.** It is about 40 lines and needs no new service or download. Grading then never needs a database stopped. The guard stays for any test run outside it.
2. **For the 8 approved Claude Code runs, option 1.** They must be comparable with the Windows baseline.
3. **If Claude Code evaluations become regular, option 2** for API tasks, with its own baseline first.
