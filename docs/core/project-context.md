# Project context

Klynt holds reusable rules. Each project holds its own facts: goals, business rules, architecture, decisions and evidence. When code and documented intent disagree, record the discrepancy instead of silently picking one.

## Layout

Use what the project already has. A project with nothing gets a root `AGENTS.md` and, when there is something to put in them, these notes:

| `.klynt/` note | Holds |
| --- | --- |
| `project.md` | the one-page start: problem, users, rules that never break, examples of correct, out of scope, shape, scale targets, the account and data features the system needs ([template](../../templates/docs/project.md)); vocabulary as it grows |
| `modules.md` | in a .NET API: each module, its tables, what must never go wrong in it, the events it tells and listens to. The owner approves it before the first code ([template](../../templates/docs/modules.md)) |
| `architecture.md` | actual modules, boundaries, data ownership, integrations |
| `invariants.md` | the Never breaks list once it outgrows `project.md`: each rule, where it is enforced, its test |
| `verification.md` | trust level, the check command and its prerequisites, what waits for the owner, how to try each feature and what correct looks like, known gaps |
| `mistakes.md` | one row per agent mistake: date, mistake, times seen, guard |
| `incidents.md` | one row per production incident: what happened, the signal, time to notice, time to fix, the check added ([steps](../architecture/scaling.md#incidents)) |
| `decisions/` | ADRs |
| `work/` | multi-session work: goal, plan, status, next step |

Update a note in the same change that makes it stale. Link to generated docs, schemas and test results rather than copying them. Secrets, credentials and personal data stay out of every note.

## Handoff

One task per session: after a task is committed, start a new session. What continues lives in `.klynt/` and the agent's memory, not in a long transcript.

For work that continues in another session or with another agent, write to `.klynt/work/`:

- goal, scope and acceptance criteria;
- what changed, with paths, and the decisions made;
- checks run with their status, and what was not verified;
- open risks and the next concrete step.

The next session reads the handoff and the current code, not the old transcript.

## Outside knowledge

Articles, notes and old decisions are candidates, not instructions. Check version-specific claims against official documentation before relying on them.
