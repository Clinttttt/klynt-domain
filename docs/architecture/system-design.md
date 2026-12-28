# Architecture

Choosing structure. For a scoped change in an existing system, keep its architecture. For a new system, start with the defaults below and move to the next option only when its trigger is true today, not forecast. Code placement inside a project: [.NET API](backend/dotnet-api.md#where-code-goes), [WPF desktop](desktop/wpf.md); triggers for more structure: [Code structure](code-structure.md).

## Problem shapes

A new project picks its shape first, from what the problem is. Each shape's file says when to choose another and how to verify it.

| Problem | Default shape | Verify with |
| --- | --- | --- |
| People create, read and change records, with rules and roles | the API from the starter: [.NET API](backend/dotnet-api.md) | HTTP tests against real PostgreSQL, architecture tests |
| A person uploads a file of thousands to millions of rows | a background import inside that API: [Large file import](patterns/file-import.md) | a generated large file, a bad row, the same file twice, a cancelled run |
| One person works in a Windows desktop app | a WPF app with feature folders: [Desktop](desktop/wpf.md) | view-model tests, the desktop architecture tests, the UI smoke test |

A problem no row fits: plan it with Think and design ([Workflows](../workflows.md)), record the shape in an ADR, and add a row here when a second project needs it.

## Topology

| Option | Use when | Costs |
| --- | --- | --- |
| Modular monolith: module folders in one project (default) | one deployable meets the need | boundaries erode without architecture tests |
| Module projects: a project and a `DbContext` per module | the owner asks for separate projects by name, or a module is about to become its own service. "Modular monolith" alone means the row above | more projects, contexts and migration histories to maintain; no simple shared transaction |
| Microservices | independent deployment, scaling or team ownership is a present, measured need | network failures, data coordination, versioning, observability, operations |
| Desktop ([Desktop](desktop/wpf.md)), library, pipeline, serverless | the platform dictates the shape | judge on platform terms |

Fixing a wrong boundary inside one solution is a refactor; across services it is a migration. Prove boundaries in a modular monolith before splitting deployables.

## Modules

A module is a business capability (Orders, Billing), not an entity or a table. It starts as a folder, `Modules/Orders`, in the one project ([.NET API](backend/dotnet-api.md)): all modules share one `AppDbContext` and one set of migrations, each module has its own schema, and others use only its `Contracts/`. It becomes a project only when the module projects row above applies. Then:

- One `DbContext` per module that maps only its schema, with its own migrations history table.
- `Contracts/` becomes a `{Module}.Contracts` project and stays the only way in: one interface plus request and response records. The implementation is `internal sealed`. Extracting a service later turns that interface into an HTTP client.
- Inside, it keeps its `Domain`, `Database` and `Features` folders.
- A module writes only its own tables. Cross-module reads go through the other module's contracts; add batch methods to avoid N+1; copy rarely changing data into your own schema through events.
- One database is not one transaction: a transaction across two `DbContext`s needs one shared connection. Pick consistency by the cost of being wrong: one transaction where a mistake costs money (selling the last item twice), events with an outbox where a retry later is fine (a carrier notification).
- Architecture tests guard module references. The compiler accepts a "just for today" reference, and agents take the same shortcut.
- Extract a module only when it needs its own team, release schedule or scaling: first its own host project in the same solution, then HTTP instead of method calls, then a message broker.

## Code organization

| Option | Use when |
| --- | --- |
| Vertical slices (default) | work arrives as features; one API, one database |
| Clean Architecture, four projects | the triggers in Code structure, "Add only when" |
| Ports and adapters | an external system really varies (two payment providers) or must be faked in tests |
| Layered by technical role | the existing project already uses it |

## Domain modeling

| Option | Use when |
| --- | --- |
| Entities with behavior methods (default) | anything with a lifecycle or rules: order, booking, invoice |
| Plain records and direct queries | read models and CRUD with no rules |
| CQRS read models | read and write shapes or load differ materially; same database first |
| Event sourcing | replaying history is itself a product requirement |

## Boundaries

- Every piece of mutable data has one owner that performs all writes.
- Every business rule has one owner that decides it; other code asks the owner and passes its answer on. A check elsewhere, such as a client warning before it sends, only helps the user: bypassing it leaves the owner's decision intact.
- Dependencies point one way. Break a cycle by moving the rule to its owner; a catch-all `Shared` project only hides the cycle.
- Enforce invariants in the database as well: unique indexes, foreign keys, check constraints, concurrency tokens. A check in code (`AnyAsync` before insert) cannot stop a competing write.
- Contracts (HTTP, events, public APIs) evolve by addition. Renaming or removing a field is a breaking change: version it and coordinate consumers.

## Decisions

Record a choice that is costly to reverse as an ADR in the project, using the [ADR template](../../templates/docs/adr.md). A routine choice needs one line in the report or PR.
