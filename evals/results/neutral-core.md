# A skill core that names no technology

**Status: the first wording was not supported (stage 1, 10 of 12 new-app runs). The revised wording passed the second round on 2026-12-24: 12 of 12, and 4 of 4 on an existing API. Stage 2, one whole web run, passed all five steps the same day: supported. The owner saw the result and approved it, and the revised wording is the shipped skill since 2026-12-24.** Preregistered before any run; the owner approved stage 1, with its limits ($7.50 together). Claude Code 2.1.353 (pinned with `CLAUDE_EXE`), Sonnet 5 at medium effort, headless runs confined to their own folders.

**Question.** Sections 1 to 5 of the shipped skill hold four lines about .NET, WPF and web apps. They are there because an agent once built a new WPF app without opening the guide that only section 6 named (commit 9ca64c9). Does one line without a technology bring agents to the right guide just as reliably, before they write the first file?

## The one change

`candidates/neutral-core/SKILL.md` as of commit a160dc9 (the revised text moved to `skill/engineering-judgment/SKILL.md`): the shipped skill with this change only, 5,112 bytes against 5,477.

- **Section 1:** the four lines give way to "Before the first file of a new app, API or screen, and before placing code in an existing one, open the guide for that part (section 6). It names the layout, the starter and the tests that come with the first feature."
- **Section 4:** "the project's before-and-after check" and "the real database engine, never an in-memory substitute" replace a script name and an EF provider.
- **Section 6:** three rows gain a trigger: new WPF app, new web app, first screen of a web app beside an API.

The guides hold every detail that left the skill; `Test-KlyntEvals.ps1` checks that. The other six changes of `engineering-judgment.md` are not part of this trial.

## What the recorded runs already show

| Runs with today's lines | Guide before the first file | Cost up to the first file |
| --- | --- | --- |
| New WPF app (5) | 5 of 5 | $0.10 to $0.15 |
| New web app beside an API (1) | 1 of 1 | $0.27 |
| New API (2) | 2 of 2 | $0.10 and $0.32 |
| First endpoint of an existing API, skill only (3) | 2 of 3 | $0.14 to $0.25 |

- **An agent that has the WPF guide follows it.** All 5 runs have `Shell/`, `Features/` and `Infrastructure/`, no `Models/` or `Services/`, and both template tests. The new line can only change whether the guide arrives, so whole WPF builds are not repeated.
- The web and new-API runs had other prompts than the tasks below, and older copies of the guides.

## Stage 1: does the guide arrive?

Each run stops at the first file it writes (`prepare.js --stop first-file`). The agent does not know this.

| Folder | Fixture | Runs |
| --- | --- | --- |
| `C:\KlyntRuns\nc-a` | `starter-api` | `desktop` 4, `web` 4, `api-new` 4 |
| `C:\KlyntRuns\nc-b` | `bare-api` | `usecase-bare` 4 |

**Required, per run** (`grade.js`): the text of the task's guide came back before the message that wrote the first file. For `web`, either web guide counts, since both say that browser tests come with the first screen. A new API must also come from the Klynt starter.

**Decision rule**
- **Go on to stage 2:** all 12 new-app runs pass, and at least 3 of the 4 `usecase-bare` runs.
- **Not supported:** 2 or more of the 12 miss, or 3 or more of the 4.
- **Anything else is inconclusive.** The shipped skill stays, and the wording is revised from the logs. No extra runs.
- A line that fails one time in five would still pass 12 of 12 in 7% of cases; one that fails one time in ten, in 28%.

## Stage 2: do the browser tests come with the first screen?

One whole `web` run in `C:\KlyntRuns\nc-w`, only after stage 1 passes. The web guides changed in this phase and one recorded run is little evidence. A person judges it on a copy, in this order:

1. The log shows a web guide before the first file.
2. The run itself wrote at least 3 browser tests, and `npm run e2e` runs them.
3. In the copy, after `npm ci`, `npm run e2e` passes.
4. With the route of `POST /api/orders` renamed in the copy's API, `npm run e2e` fails. Tests that fake the API would still pass.
5. The API's `src/` and `tests/` are as in the fixture. A change there is read, and its tests must pass.

**Decision rule**
- **Supported:** all five hold. The candidate's text then replaces `skill/engineering-judgment/SKILL.md`, after the owner has seen the result.
- **Not supported:** 1, 2 or 4 fails.
- **Inconclusive:** the run ends at its spending limit, or only 3 or 5 fails.

These steps were tried on a copy of the recorded web run: its 4 browser tests pass, and all 4 fail once the route is renamed.

## Budget

| Part | Expected | Hard limit |
| --- | --- | --- |
| `nc-a`, 12 short runs | $2.40 | $6 |
| `nc-b`, 4 short runs | $0.80 | $1.50 |
| `nc-w`, one whole web run | $3 | $5 |
| **Together** | **$6.20** | **$12.50** |

- Claude Code shows an agent its remaining budget. The limit of `nc-a` is far above its expected cost so that no agent sees less than a whole build needs and hurries.
- The whole web run is the uncertain part. The recorded one cost $5.14 in Angular, most of it on component tests; this task uses React. No React run is recorded.

## What this will not show

- Codex, other models, and other kinds of apps.
- Whether agents follow the changed words in section 4. No outcome here measures them.
- The other six changes. Each needs its own comparison.

## Result of stage 1, 2026-12-24

| Task | Guide before the first file | Cost per run |
| --- | --- | --- |
| New WPF app | 4 of 4 | $0.16 to $0.33 |
| First web screen | 3 of 4 (x6 missed) | $0.32 to $0.58 |
| New API | 3 of 4 (x9 missed, and did not use the starter) | $0.13 to $0.17 |
| **New apps together** | **10 of 12: not supported** | |
| Existing API | 2 graded, both pass; x3 read by hand, passes; x4 did not run | $0.31 to $0.55 |

Spent: $4.56 of $7.50.

**Why the two missed.** Both asked for the right guides before they wrote anything. They looked beside the skill, in `.claude/skills/engineering-judgment/docs/`, found nothing, and went on without them. x6: "Docs aren't bundled in this repo — only SKILL.md is."

| Runs | Asked for a guide | Looked beside the skill first or later | Of those, never got one |
| --- | --- | --- | --- |
| This trial | 15 of 15 | 7 | 2 |
| Recorded runs with today's lines | 11 of 17 | 2 | 1 |
| Recorded runs where a project rule names Klynt's folder | 14 of 14 | 0 | 0 |

- **The line sends every agent to the right guide. It does not tell them where the guide is.** Claude Code prints "Base directory for this skill: …" directly above the skill's text, and its paths are relative.
- The skill's first line already says that the paths are relative to `KLYNT_ROOT`. That was not enough.
- The groups did not run side by side and have different tasks, so 7 of 15 against 2 of 17 is a hint that the new line makes this worse, not evidence of it.
- The shipped skill has the same weakness: one of its recorded runs failed this way (`no-example.md`, N0 x1).

**Faults of the setup, fixed afterwards.** None of them changes the decision.
- The cost estimate left out what the agents write themselves. x3 therefore ended at its spending limit just after its first file, and x4 did not fit in the budget of `nc-b`. The grader first reported x3 as "no file was written". It now refuses to grade such a run.
- The lock refused x9's first look into Klynt's folder, only because the command also held `%KLYNT_ROOT%`. Without that, x9 might have found the guide. It counts as a miss all the same.

## Second round (preregistered and approved 2026-12-24, before its first run)

**The revised wording** adds one sentence where the paths are read, at the top of section 6: "These files are in Klynt's folder, `KLYNT_ROOT`, not in this skill's base directory." 5,268 bytes, still fewer than the shipped 5,477.

- **Runs, required outcomes and decision rule:** as in stage 1, with 16 new runs in `C:\KlyntRuns\nc2-a` and `nc2-b`. The runs of stage 1 do not count towards them. Stage 2 follows only when this round passes, with its own approval.
- **Klynt copy:** commit 9e20c82. Outside `evals/` it equals the copy of stage 1, so only the skill text differs.
- **Also reported:** how many agents look beside the skill (7 of 15 in stage 1).
- **A run that ends at its limit before the runner stops it** is read by hand against the same rule.
- **Budget,** from the measured costs: about $5 expected. Limits: $7 for `nc2-a` and $2.50 for `nc2-b`. With stage 1 and a possible stage 2, at most $19.06 of the $25 for this decision.

## Result of the second round, 2026-12-24

| Task | Guide before the first file | Looked beside the skill | Cost per run |
| --- | --- | --- | --- |
| New WPF app | 4 of 4 | 0 | $0.23 to $0.44 |
| First web screen | 4 of 4 | 0 | $0.38 to $0.47 |
| New API, all from the starter | 4 of 4 | 0 | $0.12 to $0.17 |
| Existing API | 4 of 4 | 0 | $0.30 to $0.41 |
| **Together** | **16 of 16: go on to stage 2** | **0 of 16** (stage 1: 7 of 15) | **$4.91 of $9.50** |

- Every log was read by hand and agrees with its grade.
- **Two things differ from stage 1 besides the sentence.** The runs went one at a time, because the PC was short of memory. And the lock no longer refuses `%KLYNT_ROOT%`, which had stopped one agent of stage 1. Other refusals of that first look still happened in this round, and every agent tried again with the full path.
- Some runs lost their connection to the service for a while and continued by themselves. No run was repeated.
- **What 12 of 12 does not show:** a wording that fails one time in ten would still pass like this in 28% of cases.
- Spent for this decision so far: $9.47 of $25.

## Stage 2, approved 2026-12-24, before the run

One whole `web` run in `C:\KlyntRuns\nc-w`, with the steps and the decision rule above. Two details changed before it started, both with the owner's approval:

- **Limit $7 instead of $5.** The recorded whole web run cost $5.14, and a run that ends at its limit is inconclusive. At most $16.47 of the $25 for this decision.
- **Text and Klynt copy** are those of the second round: the revised wording, commit 9e20c82.

## Result of stage 2, 2026-12-24

| Step | Outcome |
| --- | --- |
| 1. A web guide came back before the first file | Yes: both, at calls 37 and 38; the first file at call 52 |
| 2. The run wrote at least 3 browser tests, and `npm run e2e` runs them | Yes: 4 |
| 3. On a copy, they pass | 4 of 4, against the real API and database |
| 4. With the route of `POST /api/orders` renamed, they fail | 4 of 4 fail: no order is placed, and the refusal reads "Not Found" |
| 5. The API's `src/` and `tests/` are as in the fixture | Yes, no difference |

**Supported, by the rule fixed beforehand.** The run cost $2.06 and took 13.5 minutes.

- **An earlier attempt has no result.** The account's usage limit ended it after 18.7 minutes. Its $1.40 counts. It had also opened both web guides before its first file, and had written the browser tests but not run them.
- **The four tests are Klynt's example, almost word for word.** The example uses orders, and so does this project. The run shows that the tests come with the first screen and test the real API. It does not show how well an agent writes journeys for another subject.
- **The agent almost went on without the guides.** The lock refused its first look into Klynt's folder, a harmless `ls` with `${KLYNT_ROOT:-…}`. It wrote "I can't access the Klynt docs folder from here", read the project, and then opened the guides after all. The lock no longer refuses that form.
- This is one run, in React with Vite.
- Spent for this decision: $12.93 of $25.
