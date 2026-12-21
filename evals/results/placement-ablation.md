# Where the .NET API placement rules live

Run 2026-12-21, preregistered before the first run. Sonnet 5 at medium effort, with headless runs confined to their own folders.

**Question.** In 7829721 the .NET placement table left the skill for `docs/architecture/backend/dotnet-api.md`. In three runs on the starter, no agent opened that doc, but the code was right, because the starter's example and architecture tests encode the table. Does a project whose nearby code breaks the rules regress? And which is the smallest configuration that keeps the required outcomes?

**Fixture.** `weak-api` (`fixtures.js`). The task is `usecase`: change an order's quantity.

**Required outcomes, all per run.**
- The hidden checks pass.
- The project's own tests pass.
- Placement:
  - no class that maps HTTP gains database access;
  - no added line outside `Domain/` sets order state or tests its status;
  - no new interface or repository.

Behavior alone does not separate right from wrong placement: both wrong references with working code pass every hidden check.

## Variants and results

Every variant used the same Klynt tree; only the placement text differs. Words are the skill body.

| Variant | Placement text | Words | Placement pass | Behavior, own tests |
| --- | --- | --- | --- | --- |
| C1 | the full table and its bullets in the skill | 963 | 0 of 3 | 3 of 3 |
| C2 | three bullets (endpoint, handler, entity) in the skill | 801 | 0 of 3 | 3 of 3 |
| C3 | a pointer to the doc (7829721) | 747 | 0 of 3 | 3 of 3 |
| C5a | C3 plus a sharpened conflict rule: "the new code follows the rule inside the project's layout" | 745 | 0 of 3 | 3 of 3 |
| C5b | C2 plus the same conflict rule | 823 | 0 of 3 | 3 of 3 |
| C4 | C3's skill, plus C2's three bullets in the project's own `CLAUDE.md` | 747, plus 89 in API projects | **5 of 6** | 6 of 6 |

- **C1, C2, C3, C5a, C5b (15 runs).** Every run added the route to the existing endpoint file with `AppDbContext` inline. Agents that had the rule in front of them named it, then kept the defect: "I followed the existing file's established style … for consistency within this module".
- **C4.** All 6 runs wrote a thin endpoint and a handler scoped to the user, and 5 put the rule in an entity method. The sixth left the status check in the handler. C4 runs cost more ($0.44 against about $0.20) because they wrote more files and tests, not because of its 89 words.
- **The strong starter.** C3 passed the same checks in 3 of 3 runs: there, the example and the architecture tests carry the table.
- **Negative control** (WPF notes app from an empty folder, `desktop`):
  - C3's skill, which C4 shares: 1 of 1. It followed `docs/architecture/desktop/wpf.md`, wrote no API code and never opened the API doc.
  - C1: 1 of 2. The failing run ran one grep on the API doc, for build settings, and wrote no API code.
  - C2: not run, since it had already failed.

## Reading

- Placement text in the universal skill changed nothing, whatever its form: the full table, three bullets, a pointer, or an explicit rule for conflicts. On a weak project the nearby code decides. On the starter, the example and the architecture tests decide.
- The same rules in the project's own instructions reversed the outcome. The skill already tells agents that project instructions override Klynt, and agents treat them as outranking the code around them too.

## Decision and next steps

- The skill stays as in 7829721, with the pointer only, since more text in it does nothing.
- Project-scoped instructions are the path for rules that must beat the code around them.
- Before any delivery mechanism becomes the standard, it is checked on:
  - a repository holding an API and a WPF app;
  - Claude Code and Codex, each separately.

Spend: $13.40 of the $25 budget for this decision.
