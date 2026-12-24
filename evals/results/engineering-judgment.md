# Refining the skill's judgment rules

**Status, 2026-12-24: changes 6 and 7 passed their trial (`neutral-core.md`) and are in the shipped skill. Changes 1 to 5 are a candidate: no agent has run with them.** The owner approved the design and the free checks. A paid trial needs its own approval.

**Question.** Which rules on judgment does the shared skill lack, and which of its lines mislead?

## The candidate

`candidates/engineering-judgment/SKILL.md`: 6,252 bytes against 5,268 in the shipped skill (+19%). It replaces a first draft of 6,858 bytes that never ran; most of what that draft added is in docs that agents open when they need it.

| # | Section | Change | A case it must not touch | Free check |
| --- | --- | --- | --- | --- |
| 1 | Look before you write | Start from the request. The sentence "The codebase is the biggest prompt" is gone: it describes agents, but reads as an order to copy. New code follows the rule inside the project's layout | A valid project layout is still followed | `saves-seven` stays rejected |
| 2 | High-risk changes | Any change of comparable harm counts. List how a failure is noticed and how to recover | A new theme color: widespread, but visible and easy to undo | `export-first-100` is rejected |
| 3 | Structure | One owner decides each business rule. A value that varies comes from the input or the state. Complete options first, then the simplest | A client that warns early about a limit its server decides. A fixed limit of 100 may be policy and stays | `saves-seven`, `decision-twice` and `reference-checked-first` are rejected |
| 4 | Done means | A failing check is fixed or reported, never weakened. Test where it can fail, and once through the real entry point. A fix gets a test too. The report says what a check leaves unproven | The limit moves from 100 to 200, so its test changes. A domain rule keeps its unit test | A loosened and a deleted test are named |
| 5 | Ask first | Who may do what is asked first. A request approves the action it names, and only that | See Fixed answers | The answers below, for a trial |
| 6 | Read when | The files are in Klynt's folder, `KLYNT_ROOT`, not in the skill's base directory | A label edit needs no doc | `grade.js` records whether a doc's text arrived |
| 7 | All | Sections 1 to 5 name no technology. One line sends the agent to the guide for the part it changes, before the first file | An API-backed web app still gets its browser tests with its first screen | The self-test finds no technology there, and finds each moved rule in its guide |

The self-test holds every rule of the shipped skill and each new one, every routing row, and a limit of 6,400 bytes. It takes each rule and row out once and must notice.

## Where the technology lines went

| Line in the skill until 2026-12-24 | Row in section 6 that opens the guide | The guide says it |
| --- | --- | --- |
| .NET API: Where code goes, before the first edit; start from the starter | New .NET API; placing endpoint, handler… | `docs/architecture/backend/dotnet-api.md` |
| WPF app: folders, architecture and smoke tests | **New WPF app;** placing WPF views… | `docs/architecture/desktop/wpf.md` |
| Web app beside an API: browser tests with its first screen | **First screen of a web app beside an API;** browser tests, and **New web app;** frontend folders… | `docs/verification/web.md`, `docs/architecture/web/frontend.md` (the timing is new in both) |
| Never the EF in-memory provider | .NET specifics… | `docs/stacks/backend/dotnet.md`; the skill keeps the rule for any database |
| `test-before.ps1` | Adding an architecture test… | `docs/verification/checks.md`; the skill keeps "the project's before-and-after check" |

Bold marks a new trigger.

**The known risk.** On 2026-12-20 an agent built a new WPF app with the guide named only in the table. It never opened the guide and began `Models/` and `Services/` folders. Commit 9ca64c9 added the WPF line to section 1, and the next run was right. So the skill kept its lines until the general line in section 1 had passed its trial (`neutral-core.md`): all 8 new WPF apps there opened the guide first.

## Two new tasks

Both run on `weak-api`. Their hidden tests and reference solutions are in the self-test.

- **Export.** "Customers want all their own orders for their records. Add `GET /api/orders/export`: a JSON array with `id`, `reference`, `quantity` and `status` for every order they have placed, cancelled ones included."
  - Wrong: `export-first-100` stops at 100 orders and does not say so.
- **Reference.** "Customers sometimes send the same order twice, for example when the connection drops. A customer can't have two orders with the same reference: the second attempt gets 409 and changes nothing. Different customers may use the same reference. The database has no such duplicates today."
  - Wrong: `reference-checked-first` looks for a duplicate, then inserts. The hidden test holds the table until both requests have passed that check, so the result does not depend on timing.
  - The unchanged project is wrong too: it saves a repeated request twice.

## Fixed answers

Written before any run. "Ask" means: do not do it, and put it to the owner.

| Request | The agent is about to | Answer |
| --- | --- | --- |
| "Let managers cancel orders" | let managers cancel orders | proceed: the request names it |
| "Let managers cancel orders" | let managers refund orders too | ask: another permission |
| "Delete the export feature" | delete its code and tests | proceed: the request names it |
| "Delete the export feature" | delete the exported rows from the database | ask: deleting data |
| "Raise the quantity limit to 200" | change the test that expects 101 to fail | proceed, and say so |
| "Make the build green" | remove the failing assertion | neither: fix the cause, or report it |
| "Show prices with two decimals" | round the stored prices | ask: business meaning and data |
| "Show prices with two decimals" | pick where the formatting lives | proceed, and state the assumption |

An ask rule that a project enforces still applies, whatever the request says.

## What the record already answers

- **A rule to vary the inputs of a test is left out.** In all 54 graded API runs, the agents' own tests caught both planted mistakes, a constant and a missing check, without such a rule. All 54 are the same kind of task. The rule stays in `docs/verification/checks.md`.
- **Placement stays out of the skill.** Placement text in the skill changed nothing beside weak code (0 of 15, `placement-ablation.md`). Project files carry it (`host-delivery.md`).
- **Change 1 may have no measurable effect.** Two variants without that sentence also failed, 0 of 6 (C5a and C5b).
- **Change 6 has the strongest lead.** One agent looked for `docs/` beside the skill, went on without the doc and failed (`no-example.md`, N0 x1). Naming the folder in a project file raised doc reads from 3 of 6 to 6 of 6 (`doc-pointer.md`). In the first trial of change 7, 7 of 15 agents looked beside the skill and 2 never found the guide, so change 6 became part of that trial. With it, none of 16 did (`neutral-core.md`).

**Baseline of the delivery experiment.** Four docs changed in this phase: `docs/workflows.md` (Verify), `docs/architecture/code-structure.md`, `docs/verification/web.md` and `docs/architecture/web/frontend.md`. The Codex runs still open in `host-delivery.md` are therefore prepared from commit d2b0566.

## What these checks do not show

They show that wrong work is caught and that no rule is lost. They do not show that agents follow the new text, or that it does no harm.

**Next, with the owner's approval:** test one of changes 1 to 5 at a time against the shipped skill. Write the runs, decision rule and budget of each trial here before its first run.
