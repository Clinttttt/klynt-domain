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
- A new .NET API starts from the Klynt starter (`Klynt Architecture/dotnet-api.md`), so the first feature already has an example to copy.

## 2. Pick the depth

| Depth | When | Do |
| --- | --- | --- |
| Light | local and reversible: typo, rename, small fix | change it, run the closest check |
| Standard | new behavior | write the acceptance criteria as observable outcomes, build, test each one |
| Rigorous | touches auth, money, data deletion or migration, concurrency, a public contract, or a release | also list invariants and failure cases first, test them against the real database, ask before anything irreversible |

Risk beats size: a one-line authorization change is Rigorous.

## 3. House rules: where code goes

| Part | Owns | Wrong-place signal → fix |
| --- | --- | --- |
| Endpoint / controller | bind the request, declare the auth policy, call one handler, map its result to HTTP | uses `DbContext`, branches on business data, or grows past ~15 lines → move the logic into the handler |
| Handler (one per use case) | run the use case: load, call domain methods, save, return a result | takes `HttpContext`, returns `IResult`/`IActionResult`, or calls another handler → take plain values, return a result |
| Domain entity | invariants and state changes, exposed as methods | state set from outside (`order.Status = ...`), EF attributes, I/O → add a method such as `order.Cancel(now)` |
| Infrastructure | `DbContext`, EF configuration, external clients shared by 2+ modules | business rules → move them to the entity or handler |
| `Program.cs` / DI | wiring and middleware order | logic → move it to its owner |

Names vary by project (handler, use case, application service); the split does not.

- Separating these parts is not over-engineering: a handler is one class with no interface of its own. Over-engineering is adding an interface, layer, library or pattern before its trigger fires; the triggers are in `Klynt Architecture/code-structure.md`, section "Add only when".
- Expected failures (not found, conflict, validation, forbidden) return as a result value; unexpected faults stay exceptions, handled once at the HTTP boundary as ProblemDetails.
- Authorization happens twice: the endpoint declares the policy, the handler scopes every query to the current user or tenant.

## 4. Done means

- Each acceptance criterion has a status: PASS, FAIL, NOT RUN or BLOCKED. A check you did not run is NOT RUN.
- New behavior has a test that fails without the change. Database behavior is tested against the real provider, never the EF in-memory provider.
- The diff holds only the requested change: no drive-by formatting, speculative options or dead code.
- The report lists files changed, evidence, what was not verified, and any house-rule mismatch found.

## 5. Ask first

Changing business meaning, deleting or migrating data, exposing data, breaking a public contract, adding a package no Klynt file names, publishing or deploying. For any other reversible choice: decide, state the assumption in one line, continue.

## 6. Read when

| Trigger | File |
| --- | --- |
| Placing endpoint, handler, validator, domain or persistence code; before adding an interface, layer, library or pattern | `Klynt Architecture/code-structure.md` |
| New .NET API; no existing use case to copy; Minimal APIs or controllers; result, validation, mediator, sign-in or permission setup | `Klynt Architecture/dotnet-api.md` |
| Choosing structure or shape: new project or module, file import, monolith vs services, layers, DDD, CQRS | `Klynt Architecture/ARCHITECTURE.md` |
| .NET specifics: solution setup, EF Core, DI, async, errors and exceptions, validation, security, testing, logging, performance | the matching section of `klynt Agent/stacks/dotnet/dotnet.md` |
| WPF desktop code | `klynt Agent/stacks/dotnet/wpf.md` |
| PostgreSQL schema, keys, indexes, query plans, locking, migrations on live data, Testcontainers, PostGIS, Drizzle | the matching section of `klynt Agent/stacks/database/postgresql.md` |
| HTTP API contract (routes, status codes, errors, paging), browser sign-in, CORS, web security, frontend structure | the matching section of `klynt Agent/stacks/web/web.md` |
| Angular code | `klynt Agent/stacks/web/angular.md` |
| React, Next.js or Vite code | `klynt Agent/stacks/web/react.md` |
| Remote calls, retries, idempotency, events, outbox, saga | `Klynt Architecture/integration-patterns.md` |
| Exploring, designing, debugging, refactoring, reviewing, verifying, optimizing, releasing, teaching | the matching section of `Klynt Mode/MODE.md` |
| Adding an architecture test or analyzer; the same agent mistake happened twice | `Klynt Architecture/verification/VERIFICATION.md` |
| Writing docs, ADRs, handoffs, or editing Klynt itself | `klynt Agent/core/writing-conventions.md` |
