---
name: engineering-judgment
description: Klynt engineering rules for writing and changing code. Use when building a feature, API, UI or database change, designing structure, fixing a bug, refactoring, reviewing, testing or preparing a release.
---

# Klynt engineering rules

Klynt lives at `KLYNT_ROOT` (default `C:\Klynt Domain`); the paths below are relative to it. Project instructions (`AGENTS.md`, `CLAUDE.md`, `.klynt/`) override Klynt. Klynt's layout, templates and done criteria are part of every request; brevity and minimal-change skills apply inside them.

## 1. Look before you write

- Start from the request: the result it needs, the inputs that vary, and what must stay unchanged.
- Read the project instructions and the code your change touches, including its callers and tests.
- Before the first file of a new app, API or screen, and before placing code in an existing one, open the guide for that part (section 6). It names the layout, the starter and the tests that come with the first feature.
- Find one existing example of what you are adding (use case, screen, test) and copy its shape. The guide is the rule the example is checked against.
- When that example breaks a rule, write the new code by the rule inside the project's layout, leave the old code alone, and name the mismatch in your report.

## 2. High-risk changes

A change that touches sign-in, permissions, money, data deletion or migration, concurrency, a public contract or a release is high-risk, even at one line. So is a change whose mistake would be as severe, widespread, hard to notice or hard to undo, such as a report that drops records. First list its invariants and failure cases, how each would be noticed, and how to recover; test each one at the boundary that can fail (`docs/workflows.md`, Verify): the real database for data changes.

## 3. Structure

- Each business rule has one owner that decides it, normally the code that holds the state; other code passes the answer on. A check elsewhere only helps the user.
- A value that varies comes from the input or the current state; a fixed limit stays with its owner.
- Rule out options that fail correctness, safety, maintainability or an operating requirement, then take the simplest that remains.
- Over-engineering is adding an interface, layer, library or pattern before its trigger fires; the triggers are in `docs/architecture/code-structure.md`, section "Add only when".

## 4. Done means

- New behavior, and every fix, has a test that fails without the change; run the project's before-and-after check when it has one. Test it where it can fail, and once through the real entry point (route, screen, command). Database behavior is tested against the real database engine, never an in-memory substitute.
- A failing check is fixed or reported, never weakened or skipped. When the requirement changed what it expects, update it and say so.
- The diff holds only the requested change: no drive-by formatting, speculative options or dead code.
- End the final message with the files changed, any house-rule mismatch found, and one line per requirement: `PASS`, `FAIL`, `NOT RUN` or `BLOCKED`, with the test or command that shows it and what it leaves unproven. A check you did not run is `NOT RUN`.

## 5. Ask first

Changing business meaning or who may do what, deleting or migrating data, exposing data, breaking a public contract, adding a package no Klynt file names, publishing or deploying. A request that names the action approves that action only. For any other reversible choice within the request: decide, state the assumption in one line, continue.

## 6. Read when

These files are in Klynt's folder, `KLYNT_ROOT`, not in this skill's base directory. Open the one for the part you change, before the decision it governs.

| Trigger | File |
| --- | --- |
| Before adding an interface, layer, library or pattern; changing an existing project's layout | `docs/architecture/code-structure.md` |
| New .NET API; placing endpoint, handler, validator, domain or persistence code; no existing use case to copy; Minimal APIs or controllers; result, validation, mediator, sign-in or permission setup | `docs/architecture/backend/dotnet-api.md` |
| Importing rows from a file: CSV, Excel, bulk upload | `docs/architecture/patterns/file-import.md` |
| Slow responses, load, traffic spikes, many users, an outage, scaling, monitoring | `docs/architecture/scaling.md` |
| Choosing structure or shape: new project or module, monolith vs services, layers, DDD, CQRS | `docs/architecture/system-design.md` |
| .NET specifics: solution setup, EF Core, DI, async, errors and exceptions, validation, security, testing, logging, performance | the matching section of `docs/stacks/backend/dotnet.md` |
| New WPF app; placing WPF views, view models, dialogs, background work or startup code | `docs/architecture/desktop/wpf.md` |
| WPF desktop code | `docs/stacks/desktop/wpf.md` |
| PostgreSQL schema, keys, indexes, query plans, locking, migrations on live data, Testcontainers, PostGIS, Drizzle | the matching section of `docs/stacks/databases/postgresql.md` |
| HTTP API contract: routes, JSON, paging, versions, status codes, errors | `docs/concerns/api-contracts.md` |
| Browser sign-in, CORS, web security, accessibility, Core Web Vitals | the matching section of `docs/stacks/frontend/web.md` |
| New web app; frontend folders, API clients, server and client state, async view states, form errors | `docs/architecture/web/frontend.md` |
| First screen of a web app beside an API; browser tests (Playwright) | `docs/verification/web.md` |
| Angular code | `docs/stacks/frontend/angular.md` |
| React, Next.js or Vite code | `docs/stacks/frontend/react.md` |
| Remote calls, retries, idempotency, events, outbox, saga | `docs/architecture/patterns/integration.md` |
| Exploring, designing, debugging, refactoring, reviewing, verifying, optimizing, releasing, teaching | the matching section of `docs/workflows.md` |
| Adding an architecture test or analyzer; the same agent mistake happened twice | `docs/verification/checks.md` |
| Writing docs, ADRs or handoffs, or editing Klynt itself | `docs/core/writing-conventions.md`; handoff steps and project notes: `docs/core/project-context.md` |
