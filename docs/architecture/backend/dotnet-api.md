# .NET API

Where code goes in a .NET API, starting a new one, and adding a part the project has no example of. Triggers for more structure, in any stack: [Code structure](../code-structure.md).

## Where code goes

Place new code by this table before the first edit. In an existing project, keep its layout ([Code structure](../code-structure.md), Existing projects).

| Part | Owns | Wrong-place signal → fix |
| --- | --- | --- |
| Endpoint / controller | bind the request, declare the auth policy, call one handler, map its result to HTTP | uses `DbContext`, branches on business data, or grows past ~15 lines → move the logic into the handler |
| Handler (one per use case) | run the use case: load, call domain methods, save, return a result | takes `HttpContext`, `ClaimsPrincipal` or `IFormFile`, returns `IResult`/`IActionResult`, or calls another handler → take plain values, return a result |
| Domain entity | invariants and state changes, exposed as methods | state set from outside (`order.Status = ...`), EF attributes, I/O → add a method such as `order.Cancel(now)` |
| `Common/` | what every module uses: `DbContext`, sign-in checks, error responses, clients shared by 2+ modules | names a module, or holds business rules → move it into the module |
| `Program.cs` | one line per module, and the middleware order | logic → move it to its owner |

Names vary by project (handler, use case, application service); the split does not.

- Expected failures (not found, conflict, validation, forbidden) return as a result value; unexpected faults stay exceptions, handled once at the HTTP boundary as ProblemDetails.
- Authorization happens twice: the endpoint declares the policy, the handler scopes every query to the current user or tenant.
- A module is a business area (Orders, Users) with its own database schema. Other modules use only its `Contracts/`: interfaces, records and constants. When they need more, add it there and implement it inside the module.
- Same steps with a different value is one use case: `ChangeRole`, not `MakeAdmin` and `MakeMember`. A new file needs different rules: `CancelOrder`, `ApproveOrder`.
- A use case never calls another one. Behavior two use cases share goes to the entity, a provider, or a domain event.
- A feature folder holds one file per use case, a provider they share (`JwtProvider`), and the class behind a contract. A response record stays in the file of the use case that returns it; cookies, options and rate limits go to `Common/`. A timed job is a `BackgroundService` in its use case's file that calls the handler.
- Entities inherit `BaseEntity` (`public Guid Id { get; private init; } = Guid.CreateVersion7();`), are created through a factory method that enforces invariants, and change state through methods. Time arrives as a parameter, stored as UTC. EF mapping lives in the module's `Database/`.
- Error codes live in one catalog per entity, next to it: `OrderErrors.NotFound(id)`, `OrderErrors.AlreadyCancelled`.
- Input rules live in the use case's FluentValidation validator and check shape: required, length, format, range. They run before the handler, in `ValidationBehavior` (mediator) or `ValidationFilter` (none), and stop at a field's first error. A list also needs `RuleForEach(c => c.Items).NotNull()`. Business rules stay in the entity, uniqueness in the database.
- Reads use `AsNoTracking()` and project straight into the response record.
- `TimeProvider` for time (`FakeTimeProvider` in tests). `CurrentUser` in `Common/Auth/` reads claims; handlers take it as a dependency.

Copy `templates/dotnet/ArchitectureTests.example.cs` into the test project. It checks this placement, module boundaries (types, tables, SQL) and migrations ([Enforcement](../../verification/checks.md)).

## Start and layout

Start in the empty project folder with the starter:

```powershell
& "<KLYNT_ROOT>\starter\New-KlyntApi.ps1" -Name Todo.Api
```

It creates the solution, its build settings, [build checks](../../verification/checks.md#compiler-and-analyzers), `dev.ps1` (runs the API on a throwaway database to try it), `test-before.ps1` (runs new and changed tests on the code before the change), and the layout below on PostgreSQL, with sign-in (`Modules/Users`), an example module (`Modules/Orders`: place, get, cancel), OpenAPI, health checks and passing tests. Build the first real feature in the example's shape, then delete it; the script prints the steps.

Add `-Delivery` for CI, deployment or a load test. It also creates a GitHub workflow that runs the tests on every push and the base branch's `test-before.ps1` on every pull request, Dependabot, `deploy.ps1` with `compose.yaml`, a load test ([Deploy and maintain](#deploy-and-maintain)), and `agent.ps1` for unattended tasks ([Nobody watching](../../core/trust-model.md#nobody-watching)). To add them later, run the starter with the same `-Name` and `-Delivery` in an empty folder and copy what is missing.

A modular monolith: one project, a folder per module (a business area), a file per use case:

```text
src/Project.Api/
├── Program.cs                         one line per module, the middleware order
├── Common/
│   ├── Auth/                          JWT check, AuthCookies, CurrentUser, Csrf
│   ├── Database/                      AppDbContext, Migrations/
│   ├── Domain/                        BaseEntity, Result
│   └── Web/                           IEndpoint, ResultHttp, ValidationFilter, RateLimiting, GlobalExceptionHandler
└── Modules/{Module}/
    ├── {Module}Module.cs              Add{Module}Module() and Map{Module}Endpoints()
    ├── Permissions.cs                 only when roles grant different actions
    ├── Contracts/                     the only part other modules may use
    ├── Domain/{Area}/                 entities, {Entity}Errors.cs
    ├── Database/                      EF Core configurations, in the module's schema
    └── Features/{Area}/{UseCase}.cs   command or query, response, validator (only with input rules), handler, endpoint
```

- Types carry the use case's full name: `CancelOrder.cs` holds `CancelOrderCommand`, `CancelOrderHandler` and `CancelOrderEndpoint`. `AddUseCases` registers the module's classes whose names end in `Handler`, and its validators; `MapEndpoints` maps its endpoints.
- A new module: copy `OrdersModule.cs`, add its two lines to `Program.cs` and its `DbSet`s to `AppDbContext`, and name its schema in `ToTable("invoices", "billing")`.
- A file past ~200 lines becomes a folder with one file per type.
- `ToHttpResult()` and `ToCreated(...)` return typed results, so OpenAPI lists every response. An endpoint that does more states its return type: `async Task<Results<NoContent, ApiProblem>> (...) =>`.

## Minimal APIs or controllers

| Use | When |
| --- | --- |
| Minimal APIs (default) | new APIs, as Microsoft recommends for new projects; one endpoint class per use case |
| Controllers | the project already uses them, or it needs custom model binders or validators (`IModelBinder`, `IModelValidator`), application parts or OData |

Controllers inherit `ApiBaseController`, live with their use cases (`Modules/Orders/Features/Orders/OrdersController.cs`) and keep each action to one handler call ending in `ToHttpResult()`, like an endpoint.

## One use case

`Modules/Orders/Features/Orders/CancelOrder.cs`:

```csharp
namespace Project.Api.Modules.Orders.Features.Orders;

internal sealed record CancelOrderCommand(Guid OrderId);

internal sealed class CancelOrderHandler(AppDbContext db, CurrentUser user, TimeProvider clock)
{
    public async Task<Result> Handle(CancelOrderCommand command, CancellationToken ct)
    {
        var order = await db.Orders.SingleOrDefaultAsync(
            o => o.Id == command.OrderId && o.CustomerId == user.Id, ct);
        if (order is null) return OrderErrors.NotFound(command.OrderId);

        var cancelled = order.Cancel(clock.GetUtcNow());
        if (!cancelled.IsSuccess) return cancelled;

        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

internal sealed class CancelOrderEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/orders/{id:guid}/cancel",
            async (Guid id, CancelOrderHandler handler, CancellationToken ct) =>
                (await handler.Handle(new CancelOrderCommand(id), ct)).ToHttpResult());
}
```

The rule sits in `Order.Cancel(now)`: it returns `OrderErrors.AlreadyCancelled` or changes the state.

With a mediator, the command implements `ICommand`, the handler implements `ICommandHandler<CancelOrderCommand>`, the endpoint takes `ISender` and calls `sender.Send(command, ct)`, and validation runs in `ValidationBehavior`, which skips requests that return no `Result`.

## Sign-in

`Modules/Users` signs people in to a web app with username and password: `POST /api/users/register`, `/login`, `/refresh`, `/logout`, and `GET /api/users/me`, which the frontend calls on start.

- Signing in creates two tokens, both in HttpOnly cookies, which no script can read: a JWT access token for 15 minutes, and a random refresh token for 7 days, stored as a hash.
- When a request answers 401, the frontend calls `POST /api/users/refresh` once and repeats the request. Each refresh replaces both tokens and reads the user again.
- Logout ends the refresh token, and a role change applies at the next refresh: an access token already issued keeps working until it expires.
- `Jwt:SecretKey` signs the tokens: at least 64 random characters, one key for every server. The API does not start without it. `dev.ps1` and `deploy.ps1` create their own; otherwise use `dotnet user-secrets`, and a secret store when deployed.
- A signed-in request that changes data repeats the `XSRF-TOKEN` cookie in an `X-XSRF-TOKEN` header.
- Rate limits are policies in `Common/Web/RateLimiting.cs`, put on an endpoint with `RequireRateLimiting`; a handler holds none. Sign-in and register allow 30 attempts a minute per address (`SignInAttemptsPerMinute`), then answer 429 with `Retry-After`. Nothing counts failed sign-ins per username ([Scaling](../scaling.md)).
- Passwords have at least 15 characters, NIST SP 800-63B-4's minimum without a second factor.
- First admin: register, run `UPDATE users.users SET role = 'Admin' WHERE username = 'ana';` on the database (usernames are stored in lower case), sign in again.
- Deployed: keep the Data Protection keys in shared storage, or a deployment makes the CSRF tokens of open pages wrong. Behind a proxy, set `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`, or all users share one sign-in limit; `compose.yaml` sets it, since it publishes the API to the host's proxy only.
- Mobile apps, other services and company accounts, once a project has one: an identity provider (OpenID Connect) proves who calls, and `users` holds the role. Find the user by issuer and user id, never by email; put its GUID and role in the claims.
- A project without sign-in copies the starter's `Modules/Users`, `Common/Auth`, `Common/Web/RateLimiting.cs` and their lines in `Program.cs`.

## Deploy and maintain

- `/health/live` answers while the process runs; `/health/ready` also needs the database.
- Database commands retry transient errors (`EnableRetryOnFailure`), such as a connection the database closed during a restart or failover. Explicit transactions: [PostgreSQL](../../stacks/databases/postgresql.md), Transactions and concurrency.
- A package with a known vulnerability fails the build: NuGet's audit warnings are errors here.
- With `-Delivery`, `deploy.ps1` rehearses a release on this PC with the steps a server runs (Ship in [Workflows](../../workflows.md)). The image comes from `dotnet publish /t:PublishContainer`, without a Dockerfile, and runs as a non-root user. The CSRF keys live in the `home` volume, and the JWT key in `.deploy/settings`, so a deploy keeps everyone signed in. The API connects with its own role, which reads and writes rows only; migrations keep the owner role. `backup`, `restore-test` and the `load` tests (capacity, spike, soak) measure what [Scaling](../scaling.md) acts on.
- Metrics, traces, logs: [Scaling](../scaling.md), Signals.

## Templates

The starter has the first three rows and the architecture tests. Copy from `templates/dotnet/` when a trigger fires; a project with its own version keeps it.

| File | Copy when | Into | Then |
| --- | --- | --- | --- |
| `Result.example.cs`, `ResultHttp.example.cs` | no result type | `Common/Domain/`, `Common/Web/` | |
| `Endpoints.example.cs` | Minimal APIs | `Common/Web/` | `AddUseCases(typeof(OrdersModule))`, `app.MapEndpoints(typeof(OrdersModule))` |
| `ValidationFilter.example.cs` | input rules and no mediator | `Common/Web/` | `.AddEndpointFilter<ValidationFilter<PlaceOrderCommand>>()` |
| `Messaging.example.cs` | its row in Code structure | `Common/Messaging/` | `AddMediatR(o => { o.RegisterServicesFromAssembly(assembly); o.AddOpenBehavior(typeof(ValidationBehavior<,>)); })` |
| `ApiBaseController.example.cs` | controllers | `Common/Web/` | without a mediator, drop `Sender` and take `[FromServices] CancelOrderHandler handler` |
| `PermissionAuthorization.example.cs`, `Permissions.example.cs` | its row in Code structure | `Common/Auth/`, `Modules/{Module}/` | in the module: `AddPermissions(Permissions.ByRole)`; `.RequirePermission(Permissions.Update)`; list the file in `.codex/config.toml` |
