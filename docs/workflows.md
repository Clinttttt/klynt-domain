# Workflows

What to do differently by task type. Building is the default flow in the Klynt skill, [engineering-judgment](../skill/engineering-judgment/SKILL.md); each section here adds only its own steps and its done-criterion. Read-only requests (explore, design, review, or diagnose without a fix request) end with findings and change no files.

## Explore: understand unfamiliar code

1. Trace the real path: route → endpoint → handler → query → table. Folder names are claims; code is evidence.
2. Record findings with `file:line`.

Done: the question is answered, or the missing evidence is named.

## Think and design: decide before building

1. A new project first gets its one-page start, `templates/docs/project.md` copied to `.klynt/project.md`. Its shape comes from Problem shapes in `docs/architecture/system-design.md`, through steps 2 and 3. A new .NET API also gets its module list, approved by the owner ([.NET API](architecture/backend/dotnet-api.md#start-and-layout)).
2. State the decision, the requirement or constraint that forces it now, and what depends on it.
3. Compare the existing approach, the simplest option, and at most one real alternative. Rule out any that fails correctness, safety or an operating requirement; weigh the rest on failure behavior, coupling, operating cost, reversibility and complexity.
4. For a design, write acceptance criteria, contracts, data ownership, failure cases, and increments that each end in a check.
5. Record a decision that is costly to reverse, a new project's shape included, as an ADR from `templates/docs/adr.md`; a routine one gets a line in the report.

Done: one recommendation with its reason and the condition that would change it. A plan-only request stops here.

## Diagnose: something is broken

1. Reproduce it. Record expected versus actual, inputs and version.
2. List hypotheses and test one variable at a time; note what each test ruled out.
3. Write the regression test, see it fail, then fix the cause. Swallowed exceptions, longer timeouts, extra retries and skipped tests hide a symptom and leave the cause. When an agent caused the bug, add a row to `.klynt/mistakes.md`.

Done: the cause is shown with evidence (or remaining hypotheses are labelled as such), and the fix passes on the original reproduction.

## Refactor: same behavior, better structure

1. Add characterization tests first where coverage is thin.
2. Move in small steps, running tests after each.
3. Report behavior bugs found along the way; fix them in a separate change.

Done: the same tests pass before and after, contracts are unchanged, and the diff holds only structure.

## Review: judge a change

1. Rerun the project's check (`.klynt/verification.md`) and record its status before reading the author's report; a claim you did not rerun stays NOT RUN.
2. Read callers, contracts and tests, not just the diff.
3. Check in this order: wrong behavior, security (authorization, data exposure), data loss, concurrency, the house rules in Code structure, missing tests.
4. Write each finding as location, triggering scenario, consequence, suggested fix, and label it confirmed or suspected.

Done: findings ordered by impact; "no findings" is a valid result. A review-only request changes no code.

## Verify: prove claims

1. One row per claim: claim, check, status (PASS, FAIL, NOT RUN, BLOCKED), limits.
2. Check at the boundary that can fail: domain rule by unit test, query or constraint against the real database, route or authorization by HTTP test, UI in the running app.
3. When a change can be interrupted, repeated or arrive out of order, name the state that must survive, then test it: save, lose the reply, send the same request again and expect one effect; let two requests compete for it; on a screen, let the older search finish last. How to build it: `docs/architecture/patterns/integration.md`.
4. With a `dev.ps1`, also try it for real: `start`, then `send` the request as the right person, the wrong person and with bad input. Read the answer, the logged SQL and errors, and the rows with `sql`; then `stop`. `.klynt/verification.md`, when it exists, lists what correct looks like.
5. Keep the output small: run tests quietly and read the summary and the failures; read files by section (line ranges, `grep -n`), not whole; take one screenshot per state checked.

Done: every claim has a status, and each mock or substitute is named with what it does not prove.

## Optimize: faster or cheaper

1. Name the metric and workload; measure a baseline.
2. Profile, change one thing, measure again under the same conditions.

Done: before and after numbers; changes without a measured gain are reverted and negative results are reported.

## Ship: release

1. Identify version, target and scope; map each acceptance criterion to evidence.
2. Check that the release can go back: migrations only add, and drop later (Safe migrations, `docs/stacks/databases/postgresql.md`); secrets come from the environment or a secret store; `/health/ready` reports the database.
3. With a `deploy.ps1`: `deploy` builds one image per commit, applies migrations as a one-off step, switches, and runs a smoke test; a failed smoke test switches back. `load` measures the main request; compare with the number in `.klynt/verification.md` before changing the design.
4. State readiness as ready, conditional, not ready or unknown, with blockers.

Done: readiness is stated. Deploying, publishing or pushing tags happens only on an explicit instruction in the task.

## Learn: teaching

1. Start from what the learner knows; explain the principle before the .NET syntax.
2. Use one small example, ideally from the learner's own project.
3. In practice exercises, give hints before the solution unless the answer is requested.

Done: the learner applies the idea in a question or exercise. Delegated tasks get results, not lessons.
