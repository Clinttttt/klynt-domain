# .NET API

Where code goes in a .NET API, starting a new one, and adding a part the project has no example of. Triggers for more structure, in any stack: [Code structure](../code-structure.md).

## Where code goes

Place new code by this table before the first edit. In an existing project, keep its layout ([Code structure](../code-structure.md), Existing projects).

| Part | Owns | Wrong-place signal → fix |
| --- | --- | --- |
| Endpoint / controller | bind the request, declare the auth policy, call one handler, map its result to HTTP | uses `DbContext`, branches on business data, or grows past ~15 lines → move the logic into the handler |
| Handler (one per use case) | run the use case: load, call domain methods, save, return a result | takes `HttpContext`, `ClaimsPrincipal` or `IFormFile`, returns `IResult`/`IActionResult`, or calls another handler → take plain values, return a result |
| Domain entity | invariants and state changes, exposed as methods | state set from outside (`order.Status = ...`), EF attributes, I/O → add a method such as `order.Cancel(now)` |
| `Project.Common` | what every module uses: sign-in checks, error responses, clients shared by 2+ modules | holds business rules → move it into the module |
| `Program.cs` | one line per module, and the middleware order | logic → move it to its owner |

- Expected failures (not found, conflict, validation, forbidden) return as a result value; unexpected faults stay exceptions, handled once at the HTTP boundary as ProblemDetails.
- Authorization happens twice: the endpoint declares the policy, the handler scopes every query to the current user or tenant.
- A module is a business area with its own data and rules, in its own `DbContext` and database schema: Catalog, Orders and Delivery are three, not one Orders. Other modules use only its `Contracts/`: interfaces, records and constants. When they need more, add it there and implement it inside the module.
- A use case is one route. Same steps with a different value are one: `ChangeRole`, not `MakeAdmin` and `MakeMember`. Different rules are two: `PackOrder`, `CancelOrder`.
- A use case never calls another one. Behavior two use cases share goes to the entity, a provider, or a domain event.
- A feature folder holds one file per use case, a provider they share (`JwtProvider`), and the class behind a contract. A response record stays in the file of the use case that returns it; cookies, options and rate limits go to `Project.Common`. A timed job is a `TimedJob` in its use case's file that calls the handler.
- Entities inherit `Entity` (`public Guid Id { get; private init; } = Guid.CreateVersion7();`), are created through a factory method that enforces invariants, and change state through methods. Time arrives as a parameter, stored as UTC. EF mapping lives in the module's `Database/`.
- Error codes live in one catalog per entity, next to it: `OrderErrors.NotFound(id)`, `OrderErrors.AlreadyCancelled`.
- Input rules live in the use case's FluentValidation validator and check shape: required, length, format, range. The handler starts with `ValidateToErrorAsync`, or `ValidationBehavior` runs them (mediator); each field stops at its first error. A list also needs `RuleForEach(c => c.Items).NotNull()`. Business rules stay in the entity, uniqueness in the database.
- Reads use `AsNoTracking()` and project straight into the response record. A list that can grow returns `PagedList<T>`: `query.OrderBy(...).Select(...).ToPagedListAsync(page, pageSize, cancellationToken)`, 25 rows a page and 100 at most.
- A number that many requests change at once (stock, seats, a balance): lock the row, then call the entity (`stockItem.Reserve(quantity)`). Loading and saving without the lock answers 409 to a buyer while stock is left. Code: [Counters](../../stacks/backend/dotnet.md#counters).
- Work in another module happens through an event, never in the same handler: [.NET events](dotnet-events.md).
- `TimeProvider` for time (`FakeTimeProvider` in tests). `CurrentUser` reads claims; handlers take it as a dependency.

Copy `templates/dotnet/ArchitectureTests.example.cs` into `tests/Project.ArchitectureTests`. It checks this placement, module boundaries and migrations ([Enforcement](../../verification/checks.md)). A failure names the file and the fix, so do not read the tests first.

## Start and layout

First the module list. Copy `templates/docs/modules.md` to `.klynt/modules.md` in the empty project folder and add a row for each business area:

- Split by decision, not by table: who decides that a class is full, and who decides that an invoice is paid? Two deciders are two modules, also when one waits for the other's answer: Orders waits for Inventory's stock.
- One module only when waiting is not possible: money that leaves one account arrives in the other in the same transaction.
- Name a module in the plural or after its area (`Enrollments`, `Billing`), never like its entity.
- "Tells others" and "Listens to" name what happened (`StudentEnrolled`), and only when another module must act on it. Most modules have `-`.
- When a module can refuse what another already accepted, it tells that too. A state that waits for an answer says under "Later work" when it gives up.

Show the list to the owner and wait for a yes before any code. Then run the starter in that folder:

```powershell
& "<KLYNT_ROOT>\starter\New-KlyntApi.ps1" -Name Todo.Api
```

It creates the listed modules, connected and empty, the solution, its build settings, [build checks](../../verification/checks.md#compiler-and-analyzers), `dev.ps1` (runs the API on a throwaway database), `test-before.ps1` (runs new and changed tests on the code before the change), a first commit, and the layout below on PostgreSQL, with sign-in (`Modules/Users`), OpenAPI, health checks and passing tests. Build the first real feature in the example's shape: the finished modules with their tests are in `<KLYNT_ROOT>/starter/example`.

Add `-Delivery` for CI, deployment or a load test. It also creates a GitHub workflow that runs the tests on every push and the base branch's `test-before.ps1` on every pull request, Dependabot, `deploy.ps1` with `compose.yaml`, a load test ([Deploy and maintain](#deploy-and-maintain)), and `agent.ps1` for unattended tasks ([Nobody watching](../../core/trust-model.md#nobody-watching)). To add them later, run the starter with the same `-Name` and `-Delivery` in an empty folder and copy what is missing.

A modular monolith: one API project with a folder per module, one class library for what modules share, a file per use case. `Todo.Api` gives `Todo.Common`; a name without `.Api` is kept whole:

```text
src/Project.Common/                    Auth, Database, Domain (Entity, Result), Web, PagedList, ValidatorExtensions;
                                       with events also EventBus, Outbox, Inbox, Background
src/Project.Api/
├── Program.cs                         one line per module, the middleware order
└── Modules/{Module}/
    ├── {Module}Module.cs              Add{Module}Module() and Map{Module}Endpoints()
    ├── Permissions.cs                 only when roles grant different actions
    ├── Contracts/                     the only part other modules may use
    ├── Domain/{Area}/                 entities, {Entity}Errors.cs
    ├── Database/                      {Module}DbContext, Schemas, configurations, Migrations/
    └── Features/{Area}/{UseCase}.cs   command or query, response, validator (only with input rules), handler, endpoint
tests/Project.ArchitectureTests/       structure; the owner approves changes
tests/Project.UnitTests/{Module}/      entities and rules, no database
tests/Project.IntegrationTests/{Module}/  routes and events against a real PostgreSQL
```

- Types carry the use case's full name: `CancelOrder.cs` holds `CancelOrderCommand`, `CancelOrderCommandHandler` and `CancelOrderEndpoint`; a read has `...Query` and `...QueryHandler`. `AddUseCases` registers the module's classes whose names end in `Handler`, and its validators; `MapEndpoints` maps its endpoints.
- A new module later: add its row to `.klynt/modules.md`, ask the owner, then run `& "<KLYNT_ROOT>\starter\Add-KlyntModule.ps1"` in the project folder. It creates what the list has and the code does not.
- Each module has its own migrations. The first, after its first entity: `dotnet ef migrations add Initial --project src/Todo.Api --context BillingDbContext --output-dir Modules/Billing/Database/Migrations`.
- A file past ~200 lines becomes a folder with one file per type.
- `ToHttpResult()` and `ToCreated(...)` return typed results, so OpenAPI lists every response. An endpoint that does more states its return type: `async Task<Results<NoContent, ApiProblem>> (...) =>`.

## Minimal APIs or controllers

| Use | When |
| --- | --- |
| Minimal APIs (default) | new APIs; one endpoint class per use case |
| Controllers | the project already uses them, or it needs custom model binders or validators (`IModelBinder`, `IModelValidator`), application parts or OData |

Controllers inherit `ApiBaseController`, live with their use cases (`Modules/Orders/Features/Orders/OrdersController.cs`) and keep each action to one handler call ending in `ToHttpResult()`, like an endpoint.

## One use case

`Modules/Orders/Features/Orders/CancelOrder.cs`:

```csharp
namespace Project.Api.Modules.Orders.Features.Orders;

internal sealed record CancelOrderCommand(Guid OrderId);

internal sealed class CancelOrderCommandHandler(OrdersDbContext db, CurrentUser currentUser, TimeProvider timeProvider)
{
    public async Task<Result> Handle(CancelOrderCommand command, CancellationToken cancellationToken)
    {
        Order? order = await db.Orders.SingleOrDefaultAsync(
            o => o.Id == command.OrderId && o.CustomerId == currentUser.Id, cancellationToken);
        if (order is null)
        {
            return OrderErrors.NotFound(command.OrderId);
        }

        Result cancelled = order.Cancel(timeProvider.GetUtcNow());
        if (cancelled.IsSuccess)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return cancelled;
    }
}

internal sealed class CancelOrderEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/orders/{id:guid}/cancel", async (
            Guid id, CancelOrderCommandHandler handler, CancellationToken cancellationToken) =>
            (await handler.Handle(new CancelOrderCommand(id), cancellationToken)).ToHttpResult());
}
```

Explicit types and braces always; the build refuses `var` and an `if` without braces.

With a mediator, the command implements `ICommand`, the handler implements `ICommandHandler<CancelOrderCommand>`, the endpoint takes `ISender` and calls `sender.Send(command, cancellationToken)`, and validation runs in `ValidationBehavior`, which skips requests that return no `Result`.

## Sign-in

`Modules/Users` is ready to use: register, sign in, refresh, sign out. Before changing it, adding an admin, or connecting a frontend, a mobile app or company accounts: [.NET sign-in](dotnet-sign-in.md).

## Deploy and maintain

- `/health/live` answers while the process runs; `/health/ready` also needs the database.
- Database commands retry transient errors (`EnableRetryOnFailure`), such as a lost connection. Explicit transactions: [PostgreSQL](../../stacks/databases/postgresql.md), Transactions and concurrency.
- With `-Delivery`, `deploy.ps1` rehearses a release on this PC with the steps a server runs (Ship in [Workflows](../../workflows.md)). The image comes from `dotnet publish /t:PublishContainer` and runs as a non-root user. The CSRF keys live in the `home` volume, and the JWT key in `.deploy/settings`, so a deploy keeps everyone signed in. The API connects with its own role, which reads and writes rows only; the new image applies every module's migrations first, started with `--migrate`, as the owner role. `backup`, `restore-test` and the `load` tests (capacity, spike, soak) measure what [Scaling](../scaling.md) acts on.
- Metrics, traces, logs: [Scaling](../scaling.md), Signals.

## Templates

The starter has the first three rows and the architecture tests. Copy from `templates/dotnet/` when a trigger fires; a project with its own version keeps it.

| File | Copy when | Into `Project.Common` | Then |
| --- | --- | --- | --- |
| `Result.example.cs`, `ApiResults.example.cs` | no result type | `Domain/`, `Web/` | |
| `Endpoints.example.cs` | Minimal APIs | `Web/` | `AddUseCases(typeof(OrdersModule))`, `app.MapEndpoints(typeof(OrdersModule))` |
| `ValidatorExtensions.example.cs` | input rules and no mediator | its root | inject `IValidator<PlaceOrderCommand>` into the handler |
| `Messaging.example.cs` | its row in Code structure | `Messaging/` | `AddMediatR(o => { o.RegisterServicesFromAssembly(assembly); o.AddOpenBehavior(typeof(ValidationBehavior<,>)); })` |
| `ApiBaseController.example.cs` | controllers | `Web/` | without a mediator, drop `Sender` and take `[FromServices] CancelOrderCommandHandler handler` |
| `PermissionAuthorization.example.cs`, `Permissions.example.cs` | its row in Code structure | `Auth/`; `Modules/{Module}/` in the API | in the module: `AddPermissions(Permissions.ByRole)`; `.RequirePermission(Permissions.Update)`; the owner lists the file in `.codex/config.toml` |
