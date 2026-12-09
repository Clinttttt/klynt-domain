# .NET

House choices and pitfalls that differ from what a model writes by default. Read the section that matches the task. Placement of code: [Code structure](../../../Klynt%20Architecture/code-structure.md).

## Baseline

- Read the target framework from the `.csproj` and `global.json`, not from the installed SDK. Change versions only when asked.
- Use the framework before a package: `TimeProvider`, `AddProblemDetails()` with `UseExceptionHandler()`, `IExceptionHandler`, built-in rate limiting, `IHttpClientFactory`, `System.Text.Json`. A package no Klynt file names needs the owner's approval.
- Solution root: `Directory.Build.props` (`TargetFramework`, `Nullable` enable, `ImplicitUsings` enable, `TreatWarningsAsErrors` true), `Directory.Packages.props` (`ManagePackageVersionsCentrally` true; each version once as `<PackageVersion>`, so project files carry `<PackageReference>` without `Version`), and `.editorconfig`.

## C#

- Types are `internal sealed` unless another assembly needs them. Commands, queries and DTOs are `record`s.
- Resolve nullable warnings by guarding or fixing the flow. Use `!` only where an invariant guarantees a value, with a one-line comment.
- Early returns over nesting. Inheritance, reflection and generics wait for a second real use.
- Rethrow with `throw;` (`throw ex;` resets the stack trace).

## ASP.NET Core

- Endpoints stay thin (Code structure).
- Validation: input shape in the slice's FluentValidation `Validator` (Code structure, Placement rules), business rules in the domain, uniqueness and relations in the database; each catches what the others cannot. `ValidationBehavior` and `ValidationFilter` replace the unsupported `FluentValidation.AspNetCore` auto-validation package.
- Errors leave as ProblemDetails. Responses carry the error code and a safe message, never exception text or stack traces.
- Authorization: `RequireAuthorization(policy)` on the endpoint plus an owner or tenant filter in the handler. Authentication proves identity, not access to this record.
- Pass the endpoint's `CancellationToken` into every async call.

## EF Core

- One `DbContext` per request scope, one operation at a time on it (`Task.WhenAll` over one context throws).
- Reads: `AsNoTracking()` plus projection into the response record. Load tracked entities only to change them.
- Including two or more collections: compare `AsSplitQuery()` with the single query; split avoids the cartesian explosion at the cost of round trips.
- `ExecuteUpdateAsync` and `ExecuteDeleteAsync` skip the change tracker and concurrency tokens: put the expected state in the `Where` and check the affected-row count.
- Concurrency: a concurrency token (`xmin` on PostgreSQL, `rowversion` on SQL Server); treat `DbUpdateConcurrencyException` as a business conflict (409), not a retry.
- Read every generated migration for drops, column renames scaffolded as drop and add, and missing backfills. Apply migrations to shared or production databases only on the owner's instruction.
- Stable `OrderBy` before `Skip`/`Take`.
- Handlers use `AppDbContext` directly.

## Dependency injection

- `DbContext` and anything holding it are scoped. A singleton holding a scoped service is a bug; `ValidateScopes` and `ValidateOnBuild` (on in Development) catch it at startup.
- A `BackgroundService` creates a scope per unit of work through `IServiceScopeFactory`.
- Assembly scans register the repeating parts once: `AddEndpoints(assembly)`, `AddValidatorsFromAssembly(assembly, includeInternalTypes: true)`, and the mediator's handlers. Without a mediator, one scan registers every class named `Handler` (the starter's `ApplicationServices`). Other interfaces follow the Code structure triggers.

## Async and concurrency

- `await` all the way. `.Result`, `.Wait()` and `async void` (outside event handlers) are bugs.
- `lock` and `SemaphoreSlim` protect one process. Protect durable state with a unique index, a concurrency token, or a conditional `UPDATE ... WHERE state = expected`.
- Bound parallel work with `Parallel.ForEachAsync` and `MaxDegreeOfParallelism`, or a `Channel`; user-sized input never feeds an unbounded `Task.WhenAll`.
- `OperationCanceledException` from the request token is cancellation, not a failure to log.

## Errors

- Expected outcome: a result value with an error from the entity's catalog.
- Unexpected fault: an exception, handled once at the edge: a 500 ProblemDetails, logged once.

```csharp
builder.Services.AddProblemDetails();
app.UseExceptionHandler(new ExceptionHandlerOptions
{   // Development throws on bad input (malformed JSON, unparsable route or query value): keep it a 400
    StatusCodeSelector = ex => ex is BadHttpRequestException bad ? bad.StatusCode : StatusCodes.Status500InternalServerError,
});
app.UseStatusCodePages();   // errors without a body (401, 403, unknown route) get a ProblemDetails body too
```

- Add a `GlobalExceptionHandler : IExceptionHandler` in `Infrastructure/Http/` only to translate specific exceptions, such as `DbUpdateConcurrencyException` to 409. Since .NET 10 the middleware no longer logs an exception that a handler handles, so the handler logs it.
- Catch only to recover, translate or add context.

## Security

- Secrets live in user-secrets locally and a secret store when deployed; never in `appsettings.json`, code, logs or docs.
- Every query returning user data filters by owner or tenant in the handler. Test the cross-user case: user A asks for user B's id and gets 404.
- Passwords through ASP.NET Core Identity or `PasswordHasher<T>`, encryption through the Data Protection API; hand-written crypto is never acceptable.
- Authorization by permission: each role maps to `module.action` permissions in one place and each endpoint requires one. Self-issued tokens carry the permissions as claims (`Klynt Architecture/templates/Permissions.example.cs`); with another issuer, each permission is a policy over its roles in `AuthenticationServices`: `.AddPolicy("orders.update", p => p.RequireRole("Admin"))`.
- Self-issued JWTs (`Klynt Architecture/templates/TokenService.example.cs`): access tokens live 15 minutes, so a role change lands at the next refresh. Refresh tokens are 32 random bytes stored as a SHA-256 hash, rotated on every refresh and revoked on logout. The signing key comes from user-secrets or a secret store.
- Raw SQL through `FromSql($"... {id}")` (parameterized). String concatenation into SQL is an injection bug.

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
- Add OpenTelemetry when requests cross processes or the app runs in production.

## Performance

- Tools: BenchmarkDotNet for code paths, `dotnet-counters` and `dotnet-trace` for running apps, the query plan for SQL. The workflow is in `Klynt Mode/MODE.md`, Optimize.
- Look at queries (N+1, missing index, over-fetching) and I/O before allocations or syntax.

