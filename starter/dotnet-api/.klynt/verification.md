# Verification

**Trust level 2, Tested**: the build and tests check every change, and each planted mistake fails them. You may build and test on your own; the owner runs the app and judges the result. Level 3 comes when a fresh agent fixes a planted bug with before/after proof. The levels are in Klynt's `docs/core/trust-model.md`.

## Check

`dotnet test` is the one check: the build refuses comments, misplaced use cases and the analyzer and banned-API mistakes, then every test runs. The database tests need Docker; when it is off, ask the owner to start it, never point them at another database, and until they have run, begin your report with "not verified". CI runs the same on every push, and `test-before.ps1` on every pull request (a `refactor` label allows a change without a test). Then, after your last edit to a test, `.\test-before.ps1` runs each new or changed test on the code before your change; put its lines in your report, and say why each `PASSES BEFORE` test stays. To try the running API: `.\dev.ps1 start`, `send`, `sql`, `stop`; `start -Dashboard` adds a page with each request's traces, SQL and logs.

## Deploy and load

`.\deploy.ps1 deploy` rehearses a release on this PC: one image per commit, migrations as a one-off step, the API on a database role that reads and writes rows only, a smoke test, and a switch back when it fails. It prints the dashboard's address for metrics, traces and logs. `rollback`, `status` and `stop` do what they say. `backup` takes a pg_dump; `restore-test` restores the newest one into a scratch database, checks it, and reports the recovery time. `load` runs the capacity test in `tests/load/load.js` at `-Rate` requests a second; `-Spike` and `-Soak` run the others. Before a second server, `tests\two-servers\rehearse.ps1` runs the last commit on two servers and checks each item of the second-server checklist.

Record each result below with the date and commit, and compare it with the Scale targets in `.klynt/project.md`. Change the design only when a measured number misses its target. A production problem gets a row in `.klynt/incidents.md`.

- Load: not measured yet.
- Recovery: not measured yet.

## Waits for the owner

Sign-in and roles, authorization policies, migrations (editing, applying, removing), packages, the build checks themselves, CI, and pushing. `.claude/settings.json` makes Claude Code stop and ask before each of these; `.codex/` is the same gate for Codex, only in the mode that `.codex/config.toml` names, and not yet proven in a live session. Codex takes no wildcards: a new module's migrations folder, `Permissions.cs` and `*Policies.cs` files are unprotected until `.codex/config.toml` lists them, and the architecture tests fail until then. Keep the file in its own module and ask the owner to add the line. When one blocks you, finish what you can, then say what you need and why.

## Known gaps

- A second agent reviews only the changes made by `agent.ps1` runs.
- Signing out ends the refresh token, and a role change applies at the next refresh; an access token already issued keeps working until it expires, 15 minutes at most.
- The sign-in limit counts attempts per address, on each server separately. Nothing slows down guesses at one username from many addresses.
