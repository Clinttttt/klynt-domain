# .NET API

Where code goes in a .NET API, starting a new one, and adding a part the project has no example of. Triggers for more structure, in any stack: [Code structure](../code-structure.md).

## Where code goes

Place new code by this table before the first edit. In an existing project, keep its layout ([Code structure](../code-structure.md), Existing projects).

| Part | Owns | Wrong-place signal → fix |
| --- | --- | --- |
| Endpoint / controller | bind the request, declare the auth policy, call one handler, map its result to HTTP | uses `DbContext`, branches on business data, or grows past ~15 lines → move the logic into the handler |
| Handler (one per use case) | run the use case: load, call domain methods, save, return a result | takes `HttpContext`, `ClaimsPrincipal` or `IFormFile`, returns `IResult`/`IActionResult`, or calls another handler → take plain values, return a result |
| Domain entity | invariants and state changes, exposed as methods | state set from outside (`order.Status = ...`), EF attributes, I/O → add a method such as `order.Cancel(now)` |
| Infrastructure | `DbContext`, EF configuration, external clients shared by 2+ modules | business rules → move them to the entity or handler |
| `Program.cs` / DI | wiring and middleware order | logic → move it to its owner |

Names vary by project (handler, use case, application service); the split does not.

- Separating these parts is not over-engineering: a handler is one class with no interface of its own.
- Expected failures (not found, conflict, validation, forbidden) return as a result value; unexpected faults stay exceptions, handled once at the HTTP boundary as ProblemDetails.
- Authorization happens twice: the endpoint declares the policy, the handler scopes every query to the current user or tenant.
- A module is a business area (Orders, Accounts). Its use cases are private to it; other modules may use its `Domain` entities, changing them only through their methods.
- Same steps with a different value is one use case: `ChangeRole`, not `MakeAdmin` and `MakeMember`. A new file needs different rules: `Cancel`, `Approve`.
- A use case never calls another one. Behavior two use cases share goes to the entity, a provider, or a domain event.
- What several use cases of one module use (a response record, a provider) lives in its `Shared/`; it moves to `Infrastructure/` when a second module uses it. A timed job lives in `Background/` and calls a use case's handler.
- Entities inherit `BaseEntity` (`public Guid Id { get; private init; } = Guid.CreateVersion7();`), are created through a factory method that enforces invariants, and change state through methods. Time arrives as a parameter, stored as UTC. EF mapping lives in the module's `Data/`.
- Error codes live in one catalog per entity, next to it: `OrderErrors.NotFound(id)`, `OrderErrors.AlreadyCancelled`.
- Input rules live in the use case's FluentValidation `Validator` and check shape: required, length, format, range. They run before the handler, in `ValidationBehavior` (mediator) or `ValidationFilter` (none). Business rules stay in the entity, uniqueness in the database.
- Reads use `AsNoTracking()` and project straight into the response record.
- `TimeProvider` for time (`FakeTimeProvider` in tests). One `CurrentUser` class in `Infrastructure/Authentication/` reads claims; handlers take it as a dependency.

Copy `templates/dotnet/ArchitectureTests.example.cs` into the test project. It checks this placement, the module folders, migrations, and that the C# has no comments ([Enforcement](../../verification/checks.md)).

## Start and layout

Start in the empty project folder with the starter:

```powershell
& "<KLYNT_ROOT>\starter\New-KlyntApi.ps1" -Name Todo.Api
```

It creates the solution, its build settings, [build checks](../../verification/checks.md#compiler-and-analyzers), `dev.ps1` (runs the API on a throwaway database to try it), `test-before.ps1` (runs each new or changed test on the code before the change), and the layout below on PostgreSQL, with sign-in (`Modules/Accounts`), an example module (`Modules/Orders`: create, get, cancel), OpenAPI, health checks and passing tests. Build the first real feature in the example's shape, then delete the example; the script prints the steps.

Add `-Delivery` when the task asks for CI, deployment or a load test. It also creates a GitHub workflow that runs the tests on every push and the base branch's `test-before.ps1` on every pull request, Dependabot, `deploy.ps1` with `compose.yaml`, a load test ([Deploy and maintain](#deploy-and-maintain)), and `agent.ps1` for unattended tasks ([Nobody watching](../../core/trust-model.md#nobody-watching)). To add these to a project made without them, run the starter with the same `-Name` and `-Delivery` in an empty folder, then copy `.github/`, `deploy.ps1`, `agent.ps1`, `compose.yaml`, `tests/load/` and the Deploy and load section of `.klynt/verification.md` into the project.

One project, Minimal APIs, one folder per module (a business area), one file per use case:

```text
src/Project.Api/
├── Modules/{Module}/            these five folders, no loose files
│   ├── Domain/                  entities, {Entity}Errors.cs
│   ├── Data/                    EF Core configurations
│   ├── Features/{UseCase}.cs    Command or Query, Response, Validator (only with input rules), Handler, Endpoint
│   ├── Shared/                  used by several use cases: response records, services (SessionCookie)
│   └── Background/              what starts by itself, such as a timer
├── Domain/Common/               BaseEntity, Result
├── Infrastructure/              Persistence/ (AppDbContext, Migrations/), Authentication/ (CurrentUser, Permissions), Http/ (ResultHttp, Csrf), providers 2+ modules use
├── Abstractions/                IEndpoint; Messaging/ only with a mediator
├── Behaviors/                   ValidationBehavior, only with a mediator
├── DependencyInjection/         one AddX() extension per concern: ApplicationServices, PersistenceServices, AuthenticationServices
└── Program.cs                   the AddX() calls, the middleware order, app.MapEndpoints()
```

- The namespace ends in the use case: `Modules/Orders/Features/Cancel.cs` holds `Command` and `Handler` in `Project.Api.Modules.Orders.Features.Cancel`. The short names never clash, and code outside writes `Cancel.Command`.
- A file past ~200 lines becomes a folder with one file per type, in the same namespace.
- `ToHttpResult()` and `ToCreated(...)` return typed results, so OpenAPI lists every response. An endpoint that does more states its return type: `async Task<Results<Ok<AccountResponse>, ApiProblem>> (...) =>`.
- OpenAPI schema ids start with module and use case (`OrdersCreateCommand`): short names repeat.

## Minimal APIs or controllers

| Use | When |
| --- | --- |
| Minimal APIs (default) | new APIs, as Microsoft recommends for new projects; one `Endpoint` per use case |
| Controllers | the project already uses them, or it needs custom model binders or validators (`IModelBinder`, `IModelValidator`), application parts or OData |

Controllers inherit `ApiBaseController`, live in the module's `Features/` (`Modules/Orders/Features/OrdersController.cs`) and keep each action to one handler call ending in `ToHttpResult()`, like an endpoint.

## One use case

`Modules/Orders/Features/Cancel.cs`:

```csharp
namespace Project.Api.Modules.Orders.Features.Cancel;

internal sealed record Command(Guid OrderId);

internal sealed class Handler(AppDbContext db, CurrentUser user, TimeProvider clock)
{
    public async Task<Result> Handle(Command command, CancellationToken ct)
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

internal sealed class Endpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/orders/{id:guid}/cancel",
            async (Guid id, Handler handler, CancellationToken ct) =>
                (await handler.Handle(new Command(id), ct)).ToHttpResult());
}
```

`Modules/Orders/Domain/Order.cs`:

```csharp
public Result Cancel(DateTimeOffset now)
{
    if (Status == OrderStatus.Cancelled) return OrderErrors.AlreadyCancelled;

    Status = OrderStatus.Cancelled;
    CancelledAt = now;
    return Result.Success();
}
```

With a mediator, `Command` implements `ICommand`, `Handler` implements `ICommandHandler<Command>`, the endpoint takes `ISender` and calls `sender.Send(command, ct)`, and validation runs in `ValidationBehavior`, which skips requests that return no `Result`.

## Sign-in

`Modules/Accounts` signs people in to a web app with a username and password: `POST /api/auth/register`, `/login`, `/logout`, and `GET /api/auth/session`, which the frontend calls when it starts.

- ASP.NET Core keeps the sign-in in an encrypted HttpOnly cookie and renews it: 7 days without use, 30 at most. Each sign-in is also a database row checked on every request, so logout and a role change take effect at once.
- A signed-in request that changes data repeats the `XSRF-TOKEN` cookie in an `X-XSRF-TOKEN` header.
- Limits, each answered with 429: 30 sign-in and register attempts a minute per address (`SignInAttemptsPerMinute`); about one password check per CPU core at once, since each costs about 0.2 s of CPU (`PasswordChecksAtOnce`); and 5 failed sign-ins per username in 15 minutes, without locking the account. A background job deletes expired sessions hourly (`SessionCleanupInterval`).
- Passwords have at least 15 characters, NIST SP 800-63B-4's minimum without a second factor.
- First admin: register, run `UPDATE accounts SET role = 'Admin' WHERE username = 'ana';` on the database (usernames are stored in lower case), sign in again.
- Deployed: keep the Data Protection keys in shared storage, or each deployment signs everyone out. Behind a proxy, set `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`, or all users share one sign-in limit; the starter's `compose.yaml` sets it, since it publishes the API to the host's proxy only.
- Mobile apps, other services and company accounts, once a project has one: an identity provider (OpenID Connect, `AddJwtBearer`) proves who calls, and `accounts` holds the role. Find the account by issuer and user id, never by email; put its GUID and role in the claims. The API never issues JWTs.
- A project without sign-in copies the starter's `Modules/Accounts`, `Csrf.cs`, `AuthenticationServices.cs` and their lines in `Program.cs`.

## Deploy and maintain

- `/health/live` answers while the process runs; `/health/ready` also needs the database.
- Database commands retry transient errors (`EnableRetryOnFailure`), such as a connection the database closed during a restart or failover. Explicit transactions: [PostgreSQL](../../stacks/databases/postgresql.md), Transactions and concurrency.
- A package with a known vulnerability fails the build: NuGet's audit warnings are errors here.
- With `-Delivery`, `deploy.ps1` rehearses a release on this PC with the steps a server runs (Ship in [Workflows](../../workflows.md)). The image comes from `dotnet publish /t:PublishContainer`, without a Dockerfile, and runs as a non-root user. The sign-in keys live in the `home` volume, so a deploy keeps everyone signed in. The API connects with its own role, which reads and writes rows only; migrations keep the owner role. `backup`, `restore-test` and the `load` tests (capacity, spike, soak) measure what [Scaling](../scaling.md) acts on.
- With `-Delivery`, the API sends metrics, traces and logs over OpenTelemetry when `OTEL_EXPORTER_OTLP_ENDPOINT` is set; `compose.yaml` runs a dashboard for them.
- With `-Delivery`, Dependabot opens one pull request a month with package updates.

## Templates

The starter has the first three rows and the architecture tests. Copy from `templates/dotnet/` when a trigger fires; a project with its own version keeps it. The starter's `ApplicationServices.cs` shows the registrations: scans, validators, JSON names for error keys, schema ids.

| File | Copy when | Into | Then |
| --- | --- | --- | --- |
| `Result.example.cs`, `ResultHttp.example.cs` | no result type | `Domain/Common/`, `Infrastructure/Http/` | |
| `Endpoints.example.cs` | Minimal APIs | `Abstractions/` | `AddEndpoints(assembly)`, `app.MapEndpoints()` |
| `ValidationFilter.example.cs` | input rules and no mediator | `Infrastructure/Http/` | `.AddEndpointFilter<ValidationFilter<Command>>()` |
| `Messaging.example.cs` | its row in Code structure | `Abstractions/Messaging/`, `Behaviors/` | `AddMediatR(o => { o.RegisterServicesFromAssembly(assembly); o.AddOpenBehavior(typeof(ValidationBehavior<,>)); })` |
| `ApiBaseController.example.cs` | controllers | `Infrastructure/Http/` | without a mediator, drop `Sender` and take `[FromServices] Cancel.Handler handler` |
| `Permissions.example.cs` | its row in Code structure | `Infrastructure/Authentication/` | `AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>()`; `.RequireAuthorization(new PermissionAuthorizeAttribute(Permissions.OrdersUpdate))` |
