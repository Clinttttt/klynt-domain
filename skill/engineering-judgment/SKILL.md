---
name: engineering-judgment
description: Klynt engineering rules for writing and changing code. Use when building a feature, API, UI or database change, designing structure, fixing a bug, refactoring, reviewing, testing or preparing a release.
---

# Klynt engineering rules

Klynt lives at `KLYNT_ROOT` (default `C:\Klynt Domain`); the paths below are relative to it. Project instructions (`AGENTS.md`, `CLAUDE.md`, `.klynt/`) override Klynt. Klynt's layout, templates and done criteria are part of every request; brevity and minimal-change skills apply inside them.

## 1. Look before you write

- Read the project instructions and the code your change touches, including its callers and tests.
- Find one existing example of what you are adding (endpoint, handler, test) and copy its shape. The codebase is the biggest prompt: new code looks like the code around it.
- When that example breaks a house rule below, write the new code by the house rule, leave the old code alone, and name the mismatch in your report.
- A new .NET API starts from the Klynt starter (`docs/architecture/dotnet-api.md`), so the first feature already has an example to copy.
- A new WPF app takes its layout from `docs/architecture/desktop.md` before the first file: `Shell/`, `Features/<Screen>/` (view and view model together), `Infrastructure/`, `Themes/`, and the desktop architecture and smoke test templates.
- A new web app beside an API gets its browser journeys with its first screen, from `docs/stacks/web.md`, Browser tests: `web/e2e/`, run by `npm run e2e`.

## 2. High-risk changes

A change that touches sign-in, permissions, money, data deletion or migration, concurrency, a public contract or a release is high-risk, even at one line: list its invariants and failure cases first, and test each one at the boundary that can fail (`docs/workflows.md`, Verify): the real database for data changes.

## 3. House rules: where code goes

| Part | Owns | Wrong-place signal → fix |
| --- | --- | --- |
| Endpoint / controller | bind the request, declare the auth policy, call one handler, map its result to HTTP | uses `DbContext`, branches on business data, or grows past ~15 lines → move the logic into the handler |
| Handler (one per use case) | run the use case: load, call domain methods, save, return a result | takes `HttpContext`, returns `IResult`/`IActionResult`, or calls another handler → take plain values, return a result |
| Domain entity | invariants and state changes, exposed as methods | state set from outside (`order.Status = ...`), EF attributes, I/O → add a method such as `order.Cancel(now)` |
| Infrastructure | `DbContext`, EF configuration, external clients shared by 2+ modules | business rules → move them to the entity or handler |
| `Program.cs` / DI | wiring and middleware order | logic → move it to its owner |

Names vary by project (handler, use case, application service); the split does not.

- Separating these parts is not over-engineering: a handler is one class with no interface of its own. Over-engineering is adding an interface, layer, library or pattern before its trigger fires; the triggers are in `docs/architecture/code-structure.md`, section "Add only when".
- Expected failures (not found, conflict, validation, forbidden) return as a result value; unexpected faults stay exceptions, handled once at the HTTP boundary as ProblemDetails.
- Authorization happens twice: the endpoint declares the policy, the handler scopes every query to the current user or tenant.

## 4. Done means

- New behavior has a test that fails without the change (`test-before.ps1`, when the project has it). Database behavior is tested against the real provider, never the EF in-memory provider.
- The diff holds only the requested change: no drive-by formatting, speculative options or dead code.
- End the final message with the files changed, any house-rule mismatch found, and one line per requirement: `PASS`, `FAIL`, `NOT RUN` or `BLOCKED`, with the test or command that shows it. A check you did not run is `NOT RUN`.

## 5. Ask first

Changing business meaning, deleting or migrating data, exposing data, breaking a public contract, adding a package no Klynt file names, publishing or deploying. For any other reversible choice: decide, state the assumption in one line, continue.

## 6. Read when

| Trigger | File |
| --- | --- |
| Placing endpoint, handler, validator, domain or persistence code; before adding an interface, layer, library or pattern | `docs/architecture/code-structure.md` |
| New .NET API; no existing use case to copy; Minimal APIs or controllers; result, validation, mediator, sign-in or permission setup | `docs/architecture/dotnet-api.md` |
| Importing rows from a file: CSV, Excel, bulk upload | `docs/architecture/file-import.md` |
| Slow responses, load, traffic spikes, many users, an outage, scaling, monitoring | `docs/architecture/scaling.md` |
| Choosing structure or shape: new project or module, monolith vs services, layers, DDD, CQRS | `docs/architecture/architecture.md` |
| .NET specifics: solution setup, EF Core, DI, async, errors and exceptions, validation, security, testing, logging, performance | the matching section of `docs/stacks/dotnet.md` |
| Placing WPF views, view models, dialogs, background work or startup code | `docs/architecture/desktop.md` |
| WPF desktop code | `docs/stacks/wpf.md` |
| PostgreSQL schema, keys, indexes, query plans, locking, migrations on live data, Testcontainers, PostGIS, Drizzle | the matching section of `docs/stacks/postgresql.md` |
| HTTP API contract (routes, status codes, errors, paging), browser sign-in, CORS, web security, frontend structure, browser tests (Playwright) | the matching section of `docs/stacks/web.md` |
| Angular code | `docs/stacks/angular.md` |
| React, Next.js or Vite code | `docs/stacks/react.md` |
| Remote calls, retries, idempotency, events, outbox, saga | `docs/architecture/integration-patterns.md` |
| Exploring, designing, debugging, refactoring, reviewing, verifying, optimizing, releasing, teaching | the matching section of `docs/workflows.md` |
| Adding an architecture test or analyzer; the same agent mistake happened twice | `docs/verification.md` |
| Writing docs, ADRs or handoffs, or editing Klynt itself | `docs/core/writing-conventions.md`; handoff steps and project notes: `docs/core/project-context.md` |
