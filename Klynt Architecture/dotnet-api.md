# .NET API

Starting a new .NET API, or adding a part the project has no example of. Placement rules and triggers for more structure: [Code structure](code-structure.md).

## Start and layout

Start in the empty project folder with the starter:

```powershell
& "<KLYNT_ROOT>\Klynt Architecture\starter\New-KlyntApi.ps1" -Name Todo.Api
```

It creates the solution, `Directory.Build.props`, `Directory.Packages.props`, `.editorconfig` and the layout below, with one example feature (Orders: create, get, cancel) on PostgreSQL, JWT bearer authentication, OpenAPI, and passing tests (xUnit, `WebApplicationFactory`, Testcontainers, architecture tests). Build the first real feature in the example's shape, then delete the example; the script prints the steps.

One project, Minimal APIs, one folder per use case:

```text
src/Project.Api/
├── Features/{Entity}/{UseCase}/   Command.cs or Query.cs, Handler.cs, Endpoint.cs, Validator.cs (only with input rules), Response.cs
├── Features/{Entity}/Shared/      types several use cases of that entity share (response record, cache keys)
├── Features/{Entity}/             services only this feature uses (TokenService), {Entity}Module.cs registering them
├── Domain/                        entities, Common/ (BaseEntity, Result), Errors/{Entity}Errors.cs
├── Infrastructure/                Persistence/, Authentication/ (CurrentUser, permissions), Http/ (ResultHttp), providers shared by 2+ features
├── Abstractions/                  IEndpoint; Messaging/ only with a mediator
├── Behaviors/                     ValidationBehavior, only with a mediator
├── DependencyInjection/           one AddX() extension per concern: ApplicationServices, PersistenceServices, AuthenticationServices
└── Program.cs                     the AddX() calls, the middleware order, app.MapEndpoints()
```

- The folder names the use case, so files and types name only their role: `Features/Orders/Cancel/Handler.cs` holds `Handler` in namespace `Project.Api.Features.Orders.Cancel`. Code outside the slice writes `Cancel.Command`.
- Short names repeat across slices, so OpenAPI schema ids take the slice as a prefix (`OrdersCreateCommand`); the starter sets this, `Endpoints.example.cs` shows it for other projects.
- `ToHttpResult()` hides the response types from OpenAPI, so each endpoint declares them: `.Produces<Response>(201)`, `.ProducesProblem(404)`, `.ProducesValidationProblem()`.
- Omit files a slice does not need. Past ~50 slices, add a domain-area level: `Features/Ordering/PlaceOrder/`.

## Minimal APIs or controllers

| Use | When |
| --- | --- |
| Minimal APIs (default) | new APIs, as Microsoft recommends for new projects; one `Endpoint.cs` per slice |
| Controllers | the project already uses them, or it needs custom model binders or validators (`IModelBinder`, `IModelValidator`), application parts or OData |

Controllers inherit `ApiBaseController`, live in the feature folder (`Features/Orders/OrdersController.cs`) and keep each action to one handler call ending in `ToHttpResult()`, like an endpoint.

## One use case

```csharp
// Features/Orders/Cancel/Command.cs: the input, plain values only
internal sealed record Command(Guid OrderId);

// Features/Orders/Cancel/Endpoint.cs: HTTP only
internal sealed class Endpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app) =>
        app.MapPost("/api/orders/{id:guid}/cancel",
            async (Guid id, Handler handler, CancellationToken ct) => (await handler.Handle(new Command(id), ct)).ToHttpResult())
           .Produces(204).ProducesProblem(404).ProducesProblem(409);
}

// Features/Orders/Cancel/Handler.cs: the use case
internal sealed class Handler(AppDbContext db, CurrentUser user, TimeProvider clock)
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

// Domain/Order.cs: the business rule, a method on Order
public Result Cancel(DateTimeOffset now)
{
    if (Status == OrderStatus.Cancelled) return OrderErrors.AlreadyCancelled;

    Status = OrderStatus.Cancelled;
    CancelledAt = now;
    return Result.Success();
}
```

With a mediator, `Command` implements `ICommand`, `Handler` implements `ICommandHandler<Command>`, the endpoint takes `ISender` and calls `sender.Send(command, ct)`, and validation runs in `ValidationBehavior`, which skips any request that does not return `Result`.

## Templates

The starter already contains `Result`, `ResultHttp`, `Endpoints`, `ValidationFilter` and the architecture tests. Copy the others from `Klynt Architecture/templates/` when their trigger fires. In a project not made from the starter, copy any template when the project has nothing that does the job; a project with its own version keeps it.

| File | Copy when | Into |
| --- | --- | --- |
| `Result.example.cs`, `ResultHttp.example.cs` | there is no result type | `Domain/Common/`, `Infrastructure/Http/` |
| `Endpoints.example.cs` | a Minimal API project without the starter | `Abstractions/` |
| `ValidationFilter.example.cs` | requests have input rules and there is no mediator | `Infrastructure/Http/` |
| `Messaging.example.cs` | its trigger in Code structure fires | `Abstractions/Messaging/`, `Behaviors/` |
| `ApiBaseController.example.cs` | the API uses controllers | `Infrastructure/Http/` |
| `Permissions.example.cs` | roles grant different actions and the API issues its own tokens | `Infrastructure/Authentication/` |
| `TokenService.example.cs` | the API issues its own JWTs | `Features/Authentication/` |
