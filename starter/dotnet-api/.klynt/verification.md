# Verification

**Trust level 2, Tested**: the build and tests check every change, and each planted mistake fails them. You may build and test on your own; the owner runs the app and judges the result. Level 3 comes when a fresh agent fixes a planted bug with before/after proof. The levels are in Klynt's `docs/core/trust-model.md`.

## Check

`dotnet test` is the one check: the build refuses the analyzer and banned-API mistakes, then every test runs. The database tests need Docker. CI runs the same on every push, and `test-before.ps1` on every pull request (a `refactor` label allows a change without a test). Then `.\test-before.ps1` runs each new or changed test on the code before your change; put its lines in your report, and say why each `PASSES BEFORE` test stays. To try the running API: `.\dev.ps1 start`, `send`, `sql`, `stop`.

## Deploy and load

`.\deploy.ps1 deploy` rehearses a release on this PC: one image per commit, migrations as a one-off step, a smoke test, and a switch back when it fails. `rollback`, `status` and `stop` do what they say. `.\deploy.ps1 load` runs `tests/load/load.js`; record its result below with the date and commit, and change the design only when a measured number misses its target.

- Load: not measured yet.

## Waits for the owner

Sign-in and roles, authorization policies, migrations (editing, applying, removing), packages, the build checks themselves, CI, and pushing. `.claude/settings.json` makes Claude Code stop and ask before each of these. When one blocks you, finish what you can, then say what you need and why.

## Known gaps

- A second agent reviews only the changes made by `agent.ps1` runs.
