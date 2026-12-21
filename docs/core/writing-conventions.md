# Writing conventions

For Klynt, project context, ADRs, reports and handoffs.

## Voice

| Document | Voice | Example |
| --- | --- | --- |
| Instructions, skills, procedures | imperative | Inspect the contract before changing it. |
| Reference, architecture, facts | neutral third person | The Orders module owns order state. |
| Status report, handoff | factual; first person only for actions taken | The PostgreSQL test failed. I did not change the schema. |
| Personal intent | first person, only when Clint wrote or approved it | I want to understand the trade-off before delegating. |

## Precision

- must is an obligation, should a default with stated exceptions, may an option.
- Describe behavior ("returns 409 on a duplicate reference"), not qualities ("robust", "seamless", "production-grade").
- Keep each fact in one place and link to it elsewhere.
- Every paragraph carries a fact, action, constraint, reason or example.
- Keep exact names of APIs, paths, commands and UI labels.

## Writing for agents (skills, AGENTS.md, Klynt itself)

- State the behavior you want. Use a prohibition only as a hard guardrail, paired with the positive target.
- Replace "where relevant", "as appropriate" and "proportionate" with the trigger: "when the change touches authorization".
- End every step on a checkable done-criterion.
- Delete any line the model already follows unprompted; settle doubts with an experiment in [evals](../../evals/README.md): the same task with and without the line.
- Put what every task needs in the skill; put what only some tasks need in its own file behind a "read when" pointer.
- Before adding a rule, try a check (test, analyzer, architecture test): see the correction loop in [Trust model](trust-model.md).
- Name every new doc in the skill's routing table or the README. `scripts/Test-KlyntDocs.ps1`, run in CI, fails on a doc nobody names and on a cited path that leads nowhere.

## Shape of a guide

A new guide (a doc in `docs/` that tells an agent how to handle one kind of work) uses these headings, in this order, and only the ones it needs. Existing docs keep their shape.

| Heading | Holds |
| --- | --- |
| Applies when | the triggers that make an agent open it, as the skill's routing row names them |
| Default | what to do when nothing below applies |
| Decision rules | the choices, each with its trigger: "when X, do Y" |
| Add only when | structure, packages or patterns, each with the trigger that justifies adding it |
| Failure cases | what goes wrong, and the signal that shows it |
| Verification | the check or test that shows the work is done |
| Related | links to neighboring docs |
