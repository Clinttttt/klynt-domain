---
name: engineering-judgment
description: Klynt engineering rules for writing and changing code. Use when building a feature, API, UI or database change, designing structure, fixing a bug, refactoring, reviewing, testing or preparing a release.
---

# Klynt engineering rules

Klynt lives at `KLYNT_ROOT` (default `C:\Klynt Domain`); the paths below are relative to it. Project instructions (`AGENTS.md`, `CLAUDE.md`, `.klynt/`) override Klynt. Klynt's layout, templates and done criteria are part of every request; brevity and minimal-change skills apply inside them.

## 1. Look before you write

- Define success from the requirement before you read the code: the observable result, the inputs that vary, and what must stay unchanged.
- Read the project instructions and the code your change touches, including its callers and tests, and note what must remain true for them.
- Find one existing example of what you are adding (endpoint, handler, view, test) and follow its shape where it meets the rules that apply: new code looks like the code around it.
- In a .NET API, open `docs/architecture/backend/dotnet-api.md`, Where code goes, before the first edit, even when an example exists: its table is the rule the example is checked against.
- When that example breaks a Klynt or project rule, write the new code by the rule inside the same layout, leave the old code alone, and name the mismatch in your report.
- A new .NET API starts from the Klynt starter (`docs/architecture/backend/dotnet-api.md`), so the first feature already has an example to copy.
- A new WPF app takes its layout from `docs/architecture/desktop/wpf.md` before the first file: `Shell/`, `Features/<Screen>/` (view and view model together), `Infrastructure/`, `Themes/`, and the desktop architecture and smoke test templates.
- A new web app beside an API gets its browser journeys with its first screen, from `docs/verification/web.md`: `web/e2e/`, run by `npm run e2e`.

## 2. High-risk changes

A change that touches sign-in, permissions, money, data deletion or migration, concurrency, a public contract or a release is high-risk, even at one line. So is any other change whose mistake would do comparable harm: severe, wide-reaching, hard to notice or hard to undo, such as a report that silently drops records. Before the edit, list its invariants and failure cases, how a test or check will detect each, and how to recover; then test each at the boundary that can fail (`docs/workflows.md`, Verify): the real database for data changes.

## 3. Structure

- Each business decision has one owner, usually the code that holds the state it protects; other code asks the owner and passes its answer on. A check elsewhere may warn early but never decides a second time.
- Values that vary come from the inputs and the current state; a fixed policy, such as a limit of 100, stays with its owner.
- Choose among complete solutions only: rule out any option that fails correctness, safety, maintainability or an operating requirement, then take the simplest that remains.
- Over-engineering is adding an interface, layer, library or pattern before its trigger fires; the triggers are in `docs/architecture/code-structure.md`, section "Add only when".

## 4. Done means

- New behavior has a test that fails without the change (`test-before.ps1`, when the project has it) and that a plausible wrong implementation would also fail: vary the inputs, include the boundaries, and check what must stay unchanged.
- The first usable path works through its real entry point (route, screen, command), tested where it can fail. Database behavior is tested against the real provider, never the EF in-memory provider.
- The diff holds only the requested change: no drive-by formatting, speculative options or dead code.
- End the final message with the files changed, any house-rule mismatch found, and one line per requirement: `PASS`, `FAIL`, `NOT RUN` or `BLOCKED`, with the test or command that shows it and what it does not prove. A check you did not run is `NOT RUN`.

## 5. Ask first

Changing business meaning or who may do what, deleting or migrating data, exposing data, breaking a public contract, adding a package no Klynt file names, publishing or deploying. For any other reversible choice within the request: decide, state the assumption in one line, continue.

## 6. Read when

Open the matching file before the decision it governs, chosen by the task and by the component you change.

| Trigger | File |
| --- | --- |
| Before adding an interface, layer, library or pattern; changing an existing project's layout | `docs/architecture/code-structure.md` |
| New .NET API; placing endpoint, handler, validator, domain or persistence code; no existing use case to copy; Minimal APIs or controllers; result, validation, mediator, sign-in or permission setup | `docs/architecture/backend/dotnet-api.md` |
| Importing rows from a file: CSV, Excel, bulk upload | `docs/architecture/patterns/file-import.md` |
| Slow responses, load, traffic spikes, many users, an outage, scaling, monitoring | `docs/architecture/scaling.md` |
| Choosing structure or shape: new project or module, monolith vs services, layers, DDD, CQRS | `docs/architecture/system-design.md` |
| .NET specifics: solution setup, EF Core, DI, async, errors and exceptions, validation, security, testing, logging, performance | the matching section of `docs/stacks/backend/dotnet.md` |
| Placing WPF views, view models, dialogs, background work or startup code | `docs/architecture/desktop/wpf.md` |
| WPF desktop code | `docs/stacks/desktop/wpf.md` |
| PostgreSQL schema, keys, indexes, query plans, locking, migrations on live data, Testcontainers, PostGIS, Drizzle | the matching section of `docs/stacks/databases/postgresql.md` |
| HTTP API contract: routes, JSON, paging, versions, status codes, errors | `docs/concerns/api-contracts.md` |
| Browser sign-in, CORS, web security, accessibility, Core Web Vitals | the matching section of `docs/stacks/frontend/web.md` |
| Frontend folders, API clients, server and client state, async view states, form errors | `docs/architecture/web/frontend.md` |
| Browser tests (Playwright) | `docs/verification/web.md` |
| Angular code | `docs/stacks/frontend/angular.md` |
| React, Next.js or Vite code | `docs/stacks/frontend/react.md` |
| Remote calls, retries, idempotency, events, outbox, saga | `docs/architecture/patterns/integration.md` |
| Exploring, designing, debugging, refactoring, reviewing, verifying, optimizing, releasing, teaching | the matching section of `docs/workflows.md` |
| Adding an architecture test or analyzer; the same agent mistake happened twice | `docs/verification/checks.md` |
| Writing docs, ADRs or handoffs, or editing Klynt itself | `docs/core/writing-conventions.md`; handoff steps and project notes: `docs/core/project-context.md` |
