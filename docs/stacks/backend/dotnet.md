# .NET

House choices and pitfalls that differ from what a model writes by default. Read the section that matches the task. Placement of code: [.NET API](../../architecture/backend/dotnet-api.md#where-code-goes).

## Baseline

- Read the target framework from the `.csproj` and `global.json`, not from the installed SDK. Change versions only when asked.
- Use the framework before a package: `TimeProvider`, `AddProblemDetails()` with `UseExceptionHandler()`, `IExceptionHandler`, built-in rate limiting, `IHttpClientFactory`, `System.Text.Json`. A new package: Ask first in the [Klynt skill](../../../skill/engineering-judgment/SKILL.md), section 5.
- Solution root: `Directory.Build.props` (`TargetFramework`, `Nullable` enable, `ImplicitUsings` enable, `TreatWarningsAsErrors` true), `Directory.Packages.props` (`ManagePackageVersionsCentrally` true; each version once as `<PackageVersion>`, so project files carry `<PackageReference>` without `Version`), and `.editorconfig`.

## C#

- Types are `internal sealed` unless another assembly needs them. Commands, queries and DTOs are `record`s.
- Resolve nullable warnings by guarding or fixing the flow. Use `!` only where an invariant guarantees a value. A new project's C# has no comments, and its build refuses one: a reason goes in a name or a test.
- Early returns over nesting. Inheritance, reflection and generics wait for a second real use.
- Rethrow with `throw;` (`throw ex;` resets the stack trace).

## ASP.NET Core

- Endpoints stay thin (Code structure).
- Validation: input shape in the use case's FluentValidation validator (Code structure, Placement rules), business rules in the domain, uniqueness and relations in the database; each catches what the others cannot. `ValidateToErrorAsync` and `ValidationBehavior` replace the unsupported `FluentValidation.AspNetCore` auto-validation package.
- Errors leave as ProblemDetails. Responses carry the error code and a safe message, never exception text or stack traces.
- Authorization: `RequireAuthorization(policy)` on the endpoint plus an owner or tenant filter in the handler. Authentication proves identity, not access to this record.
- Pass the endpoint's `CancellationToken` into every async call.

## EF Core

- One `DbContext` per request scope, one operation at a time on it (`Task.WhenAll` over one context throws).
- Reads: `AsNoTracking()` plus projection into the response record. Load tracked entities only to change them.
- Including two or more collections: compare `AsSplitQuery()` with the single query; split avoids the cartesian explosion at the cost of round trips.
- `ExecuteUpdateAsync` and `ExecuteDeleteAsync` skip the change tracker and concurrency tokens: put the expected state in the `Where` and check the affected-row count.
- Concurrency: a concurrency token (`xmin` on PostgreSQL, `rowversion` on SQL Server) on every entity a use case loads, changes and saves, as in the starter's `OrderConfiguration`; treat `DbUpdateConcurrencyException` as a business conflict (409), not a retry. A number that many requests change at once is not such a case: [Counters](#counters).
- Read every generated migration for drops, column renames scaffolded as drop and add, and missing backfills. Apply migrations to shared or production databases only on the owner's instruction.
- Stable `OrderBy` before `Skip`/`Take`; the starter throws on a page without one.
- Handlers use their module's `DbContext` directly.

### Counters

Stock, seats, a balance: lock the rows, then let the entity do the arithmetic. Without the lock, the second of two buyers gets 409 while stock is left, because each sale changes the row's concurrency token.

The module's `Database/` holds the one line of SQL. EF Core needs `xmin` named when it is the concurrency token, and the order of the ids keeps two orders for the same products from a deadlock:

```csharp
internal static class StockItemLock
{
    public static Task<List<StockItem>> LockAsync(
        this DbSet<StockItem> stockItems, IEnumerable<Guid> productIds, CancellationToken cancellationToken)
    {
        Guid[] ids = productIds.ToArray();
        return stockItems
            .FromSql($"""
                SELECT *, xmin FROM inventory.stock_items
                WHERE product_id = ANY({ids}) ORDER BY id FOR UPDATE
                """)
            .ToListAsync(cancellationToken);
    }
}
```

The use case locks, calls the entity and saves, in one transaction:

```csharp
private async Task<Result> RestockAsync(RestockItemCommand command, CancellationToken cancellationToken)
{
    List<StockItem> stockItems = await db.StockItems.LockAsync([command.ProductId], cancellationToken);
    StockItem? stockItem = stockItems.SingleOrDefault();
    if (stockItem is null)
    {
        return StockItemErrors.NotFound(command.ProductId);
    }

    Result restocked = stockItem.Restock(command.Quantity);
    if (restocked.IsSuccess)
    {
        await db.SaveChangesAsync(cancellationToken);
    }

    return restocked;
}
```

- `Handle` calls it with `db.InTransactionAsync(() => RestockAsync(command, cancellationToken), cancellationToken)`. After a lost connection the whole block runs again, so load what you change inside it.
- A check constraint, `quantity_reserved BETWEEN 0 AND quantity_on_hand`, covers code that forgets the rule.
- A command that must not happen twice, such as an order or a payment, takes a `RequestId` from the client with a unique index: the same request again returns the first result. `PlaceOrder` in the starter's example does this, and answers 409 when both arrive at the same moment. `RestockItem` leaves it out to stay short; a real delivery needs it.
- Test it with 20 at once for the last 10 pieces: 10 succeed, 10 are refused, and nothing is left. Send 20 requests when the endpoint takes the lock, and publish 20 events when a listener does ([.NET events](../../architecture/backend/dotnet-events.md#tests)). Remove `FOR UPDATE` once: the test must fail.

## Dependency injection

- `DbContext` and anything holding it are scoped. A singleton holding a scoped service is a bug; `ValidateScopes` and `ValidateOnBuild` (on in Development) catch it at startup.
- A `BackgroundService` creates a scope per unit of work through `IServiceScopeFactory`.
- Assembly scans register the repeating parts once per module: `AddUseCases(typeof(OrdersModule))` for handlers and validators, `MapEndpoints(typeof(OrdersModule))` for endpoints, and the mediator's own scan when there is one. Other interfaces follow the Code structure triggers.

## Async and concurrency

- `await` all the way. `.Result`, `.Wait()` and `async void` (outside event handlers) are bugs.
- `lock` and `SemaphoreSlim` protect one process. Protect durable state with a unique index, a concurrency token, or a conditional `UPDATE ... WHERE state = expected`.
- Bound parallel work with `Parallel.ForEachAsync` and `MaxDegreeOfParallelism`, or a `Channel`; user-sized input never feeds an unbounded `Task.WhenAll`.
- `OperationCanceledException` from the request token is cancellation, not a failure to log.

## Errors

- Expected outcome: a result value with an error from the entity's catalog.
- Unexpected fault: an exception, handled once at the edge: a 500 ProblemDetails, logged once. Development throws on bad input (malformed JSON, an unparsable route or query value), so the selector keeps it a 400; the status code pages give errors without a body (401, 403, unknown route) one.

```csharp
builder.Services.AddProblemDetails();
app.UseExceptionHandler(new ExceptionHandlerOptions
{
    StatusCodeSelector = exception => exception is BadHttpRequestException badRequest
        ? badRequest.StatusCode
        : StatusCodes.Status500InternalServerError,
});
app.UseStatusCodePages();
```

- The starter's `GlobalExceptionHandler : IExceptionHandler` in `Project.Common/Web/` turns `DbUpdateConcurrencyException` into a 409. Extend it only to translate another specific exception. Since .NET 10 the middleware no longer logs an exception that a handler handles, so the handler logs it.
- Catch only to recover, translate or add context.

## Security

- Secrets live in user-secrets locally (`dotnet user-secrets set ConnectionStrings:Default "Host=localhost;Database=..."`) and a secret store when deployed; never in `appsettings.json`, code, logs or docs.
- Every query returning user data filters by owner or tenant in the handler. Test the cross-user case: user A asks for user B's id and gets 404.
- Passwords through ASP.NET Core Identity or `PasswordHasher<T>`, encryption through the Data Protection API; hand-written crypto is never acceptable.
- Sign-in: the starter's JWT and refresh token in HttpOnly cookies, or an identity provider ([.NET sign-in](../../architecture/backend/dotnet-sign-in.md)).
- Permissions (trigger: Code structure): each module's `Permissions.cs` maps roles to `module.action` permissions and each endpoint requires one (`Permissions.example.cs` and `PermissionAuthorization.example.cs` in `templates/dotnet/`).
- Raw SQL through `FromSql($"... {id}")` (parameterized). String concatenation into SQL is an injection bug; the starter's build refuses the `...Raw` methods that allow it.

## Testing

- Domain rules: unit tests on entities, no mocks.
- Handlers and endpoints: xUnit integration tests with `WebApplicationFactory<Program>`, run by `dotnet test`, and a real database in Testcontainers. The EF in-memory provider skips SQL translation, constraints and transactions, so it proves nothing about persistence.
- Regression: write the test, watch it fail on the bug, then fix.
- Races: force the overlap with a `Barrier` or `TaskCompletionSource`, not `Task.Delay`.
- Wiring: every handler resolves from DI and every route answers in an HTTP test.
- Tests that reset a database first confirm the connection points at a disposable test database.
- Time: `FakeTimeProvider`.

## Logging and observability

- Message templates, not interpolation: `logger.LogInformation("Order {OrderId} cancelled", id)`.
- Tokens, passwords and personal data stay out of logs.
- Log an exception once, where it is handled.
- Health checks: liveness (process up) separate from readiness (dependencies reachable).
- The starter sends metrics, traces and logs over OpenTelemetry once `OTEL_EXPORTER_OTLP_ENDPOINT` is set; `dev.ps1 start -Dashboard` shows them, each request with its SQL and its outgoing HTTP calls.

## Performance

- Tools: BenchmarkDotNet for code paths, `dotnet-counters` and `dotnet-trace` for running apps, the query plan for SQL. The workflow is in `docs/workflows.md`, Optimize.
- Look at queries (N+1, missing index, over-fetching) and I/O before allocations or syntax.

