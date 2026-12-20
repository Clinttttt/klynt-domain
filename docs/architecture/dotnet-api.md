# .NET API

Starting a new .NET API, or adding a part the project has no example of. Placement rules and triggers for more structure: [Code structure](code-structure.md).

## Start and layout

Start in the empty project folder with the starter:

```powershell
& "<KLYNT_ROOT>\starter\New-KlyntApi.ps1" -Name Todo.Api
```

It creates the solution, `Directory.Build.props`, `Directory.Packages.props`, `.editorconfig`, [build checks](../verification.md#compiler-and-analyzers), `dev.ps1` (runs the API on a throwaway database to try it), `test-before.ps1` (runs each new or changed test on the code before the change), and the layout below on PostgreSQL, with sign-in (`Modules/Accounts`), an example module (`Modules/Orders`: create, get, cancel), OpenAPI, health checks and passing tests (xUnit, `WebApplicationFactory`, Testcontainers, architecture tests). Build the first real feature in the example's shape, then delete the example; the script prints the steps.

Add `-Delivery` when the task asks for CI, deployment or a load test. It also creates a GitHub workflow that runs the tests on every push and the base branch's `test-before.ps1` on every pull request, Dependabot, `deploy.ps1` with `compose.yaml`, a load test ([Deploy and maintain](#deploy-and-maintain)), and `agent.ps1`, which runs a task unattended on its own branch, has a second agent review the commit, and ends in a pull request ([Nobody watching](../core/trust-model.md#nobody-watching)). To add these to a project made without them, run the starter with the same `-Name` and `-Delivery` in an empty folder, then copy `.github/`, `deploy.ps1`, `agent.ps1`, `compose.yaml`, `tests/load/` and the Deploy and load section of `.klynt/verification.md` into the project.

One project, Minimal APIs, one folder per module (a business area), one file per use case:

```text
src/Project.Api/
├── Modules/{Module}/            what only this module uses: shared response records, services (SessionCookie)
│   ├── Domain/                  entities, {Entity}Errors.cs
│   ├── Data/                    EF Core configurations
│   └── Features/{UseCase}.cs    Command or Query, Response, Validator (only with input rules), Handler, Endpoint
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
- OpenAPI schema ids start with module and use case (`OrdersCreateCommand`); the starter sets this, `Endpoints.example.cs` shows it for other projects.

## Minimal APIs or controllers

| Use | When |
| --- | --- |
| Minimal APIs (default) | new APIs, as Microsoft recommends for new projects; one `Endpoint` per use case |
| Controllers | the project already uses them, or it needs custom model binders or validators (`IModelBinder`, `IModelValidator`), application parts or OData |

Controllers inherit `ApiBaseController`, live at the module's root (`Modules/Orders/OrdersController.cs`) and keep each action to one handler call ending in `ToHttpResult()`, like an endpoint.

## One use case

```csharp
// Modules/Orders/Features/Cancel.cs
namespace Project.Api.Modules.Orders.Features.Cancel;

internal sealed record Command(Guid OrderId);   // the input, plain values only

internal sealed class Handler(AppDbContext db, CurrentUser user, TimeProvider clock)   // the use case
{
    public async Task<Result> Handle(Command command, CancellationToken ct)
    {
        var order = await db.Orders.SingleOrDefaultAsync(
            o => o.Id == command.OrderId && o.CustomerId == user.Id, ct);   // ownership scoped here
        if (order is null) return OrderErrors.NotFound(command.OrderId);

        var cancelled = order.Cancel(clock.GetUtcNow());                    // the rule lives in the entity
        if (!cancelled.IsSuccess) return cancelled;

        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

internal sealed class Endpoint : IEndpoint   // HTTP only
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/orders/{id:guid}/cancel",
            async (Guid id, Handler handler, CancellationToken ct) => (await handler.Handle(new Command(id), ct)).ToHttpResult());
}

// Modules/Orders/Domain/Order.cs: the business rule, a method on Order
public Result Cancel(DateTimeOffset now)
{
    if (Status == OrderStatus.Cancelled) return OrderErrors.AlreadyCancelled;

    Status = OrderStatus.Cancelled;
    CancelledAt = now;
    return Result.Success();
}
```

With a mediator, `Command` implements `ICommand`, `Handler` implements `ICommandHandler<Command>`, the endpoint takes `ISender` and calls `sender.Send(command, ct)`, and validation runs in `ValidationBehavior`, which skips any request that does not return `Result`.

## Sign-in

`Modules/Accounts` signs people in to a web app with a username and password: `POST /api/auth/register`, `/login`, `/logout`, and `GET /api/auth/session`, which the frontend calls when it starts.

- ASP.NET Core keeps the sign-in in an encrypted HttpOnly cookie and renews it. Each sign-in is also a database row checked on every request, so logout and a role change take effect at once.
- A signed-in request that changes data repeats the `XSRF-TOKEN` cookie in an `X-XSRF-TOKEN` header.
- Limits, each answered with 429: 30 sign-in and register attempts a minute per address (`SignInAttemptsPerMinute`); about one password check per CPU core at once, since each costs about 0.2 s of CPU (`PasswordChecksAtOnce`); and 5 failed sign-ins per username in 15 minutes, which slows guessing without locking the account. A background job deletes expired sessions daily.
- First admin: register, run `UPDATE accounts SET role = 'Admin' WHERE username = 'ana';` on the database (usernames are stored in lower case), sign in again.
- Deployed: keep the Data Protection keys in shared storage, or each deployment signs everyone out. Behind a proxy, set `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true`, or all users share one sign-in limit; the starter's `compose.yaml` sets it, since it publishes the API to the host's proxy only.
- Mobile apps, other services and company accounts get their tokens from an identity provider (OpenID Connect; `AddJwtBearer` in the API). The API never issues its own JWTs, as Microsoft advises.
- A project without sign-in copies the starter's `Modules/Accounts`, `Csrf.cs`, `AuthenticationServices.cs` and their lines in `Program.cs`.

## Deploy and maintain

- `/health/live` answers while the process runs; `/health/ready` also needs the database.
- Database commands retry transient errors (`EnableRetryOnFailure`), such as a connection the database closed during a restart or failover. Explicit transactions: [PostgreSQL](../stacks/postgresql.md), Transactions and concurrency.
- A package with a known vulnerability fails the build: NuGet's audit warnings are errors here.
- With `-Delivery`, `deploy.ps1` rehearses a release on this PC with the steps a server runs (Ship in [Workflows](../workflows.md)). The image comes from `dotnet publish /t:PublishContainer`, without a Dockerfile, and runs as a non-root user. The sign-in keys live in the `home` volume, so a deploy keeps everyone signed in. The API connects with its own role, which reads and writes rows only; migrations keep the owner role. `backup`, `restore-test` and the `load` tests (capacity, spike, soak) measure what [Scaling](scaling.md) acts on.
- With `-Delivery`, the API sends metrics, traces and logs over OpenTelemetry when `OTEL_EXPORTER_OTLP_ENDPOINT` is set; `compose.yaml` runs a dashboard for them.
- With `-Delivery`, Dependabot opens one pull request a month with package updates.

## Templates

The starter already contains `Result`, `ResultHttp`, `Endpoints`, `ValidationFilter` and the architecture tests. Copy the others from `templates/dotnet/` when their trigger fires. In a project not made from the starter, copy any template when the project has nothing that does the job; a project with its own version keeps it.

| File | Copy when | Into |
| --- | --- | --- |
| `Result.example.cs`, `ResultHttp.example.cs` | there is no result type | `Domain/Common/`, `Infrastructure/Http/` |
| `Endpoints.example.cs` | a Minimal API project without the starter | `Abstractions/` |
| `ValidationFilter.example.cs` | requests have input rules and there is no mediator | `Infrastructure/Http/` |
| `Messaging.example.cs` | its trigger in Code structure fires | `Abstractions/Messaging/`, `Behaviors/` |
| `ApiBaseController.example.cs` | the API uses controllers | `Infrastructure/Http/` |
| `Permissions.example.cs` | its trigger in Code structure fires | `Infrastructure/Authentication/` |
