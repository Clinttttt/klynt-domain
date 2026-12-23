# Isolating the evaluations from other projects' databases

**Status: closed grading approved and built, 2026-12-23. The Claude Code sessions of `host-delivery.md` run with option 1, by the owner's decision of the same day.**

**Question.** How can the evaluations run regularly without stopping the databases of other projects on the same computer?

**Today.** Grading runs closed, so the databases can stay up. Claude Code runs still refuse to start while such a database is listening. Codex runs are not affected: their sandbox has no network.

## What was tried

Every probe used containers and listeners made for it. No project database was contacted or stopped.

| Boundary | Its own database | Other containers and the PC's ports | Services in Docker's own VM | Internet | Docker |
| --- | --- | --- | --- | --- | --- |
| Windows sandbox (MXC), network off | no | refused | refused | refused | refused |
| Windows sandbox (MXC), internet on | – | **reached** | not tried | reached | refused |
| Docker, default network (control) | – | **reached** | **reached** | reached | not given |
| Docker, internal network | reached | refused | **reached** | refused | not given |
| Docker, internal network without a gateway | reached | refused | refused | refused | not given |

- **A plain internal network is not closed.** Its gateway is an address of Docker's VM, and a container reaches whatever listens there. The first version of this page recommended it without trying that path. Docker's [isolated gateway mode](https://docs.docker.com/engine/network/port-publishing/#gateway-modes) takes the gateway away.
- **Claude Code cannot run in the Windows sandbox.** It needs the internet, which opens the PC's ports too, and Git Bash does not start there.
- **Claude Code's own sandbox** does not run on native Windows, only in WSL2, macOS and Linux ([documentation](https://code.claude.com/docs/en/sandbox-environments)).

## Grading: closed

`grade.js` runs every test of the `usecase`, `usecase-bare` and `desktop-mixed` tasks this way, the mutant checks included (`closed.js`).

- **API tests:** the .NET SDK container on an internal network without a gateway, beside a new PostgreSQL. It has no Docker, no Linux capabilities, and a read-only package cache.
- **WPF tests:** the Windows sandbox of the Codex runs, without a network.
- **Checked each time the grader starts,** once for all the runs it grades: listeners made for it, on the PC, in another container and in Docker's VM, plus the internet. An open control must reach the listeners, or the check counts as failed. If anything is open, nothing is graded.
- **The database line of `ApiFactory.cs`** is replaced in the container's copy, and only when the whole file is the fixture's. A changed file, an added or missing test project, or a test that starts a container means "not graded".
- **Both containers stop by themselves,** also when the grader is killed.

**Tried, with other projects' databases running:**

| Graded closed | Result |
| --- | --- |
| Both host rehearsals | Pass. The same solution passed when graded openly |
| Planted: the entity accepts what only the handler refuses | Fails on the entity-rule test alone |
| Planted: a test project that does not build | Graded once more, then fails as incomplete. The WPF result is there and does not hide it |
| Planted: `ApiFactory.cs` with one more line | Not graded |
| 6 recorded agent runs, copied: 3 passes and 3 failures | Every verdict, test count, placement and mutant result as recorded |

- **Time:** 4 to 6 minutes for a run of the mixed project, with its two mutants.
- **A difference:** the API tests run on Linux there. A test that depends on Windows would fail.

**Still open, behind the old guard:** the `desktop` task, whose project starts empty and drives real windows, and `--open`. Nothing else falls back to an open run, the single steps `--test` and `--mutants` included.

## Claude Code sessions: three options

| Option | Protection | Cost |
| --- | --- | --- |
| **1. Keep the guard, and run in one window** | Complete for databases while they are stopped | Databases stopped for about 35 minutes for the 8 approved runs, from recorded times |
| **2. Claude Code in a Linux container,** with a default-deny firewall | An OS boundary, always on | A sign-in token inside the container; no WPF tests; a new baseline, because the recorded runs are from Windows |
| **3. WSL2 with Claude Code's own sandbox** | An OS boundary for shell commands | As 2, plus a .NET setup in WSL2 |

Loosening the guard instead, for example to a check of ports and connection strings, is not proposed: test code that an agent writes runs outside every check.

## Recommendation for the sessions

1. **For the 8 approved Claude Code runs, option 1.** They must be comparable with the Windows baseline.
2. **If Claude Code evaluations become regular, option 2** for API tasks, with its own baseline first.
