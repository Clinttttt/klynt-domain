# Code structure

Where code goes, the default .NET API layout, and the triggers for adding structure. Responsibilities per part: section 3 of the [Klynt skill](../klynt%20Agent/integration/templates/engineering-judgment/SKILL.md).

## Existing projects

Keep the project's layout. Put new code in the part that owns it within that layout: in a controllers + services project the service method is the handler and the controller stays thin. Restructure only when asked.

## New .NET API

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
| `Messaging.example.cs` | the mediator trigger below fires | `Abstractions/Messaging/`, `Behaviors/` |
| `ApiBaseController.example.cs` | the API uses controllers | `Infrastructure/Http/` |
| `Permissions.example.cs` | roles grant different actions and the API issues its own tokens | `Infrastructure/Authentication/` |
| `TokenService.example.cs` | the API issues its own JWTs | `Features/Authentication/` |

## Placement rules

- Commands and queries carry plain values. The endpoint turns `HttpContext`, `ClaimsPrincipal` and `IFormFile` into those values.
- A slice uses its own folder, `Domain`, `Infrastructure` and the Shared folders: `Features/Shared/` for all features, `Features/{Entity}/Shared/` for one entity. Behavior two slices share goes to the entity, a shared provider, or a domain event.
- A provider used by one feature lives in that feature's folder; it moves to `Infrastructure/` when a second feature uses it.
- Entities inherit `BaseEntity` (`public Guid Id { get; private init; } = Guid.CreateVersion7();`), are created through a factory method that enforces invariants, and change state through methods. Time arrives as a parameter, stored as UTC. EF mapping lives in `Infrastructure/Persistence/Configurations/`.
- Error codes live in one catalog per entity: `OrderErrors.NotFound(id)`, `OrderErrors.AlreadyCancelled`.
- Input rules live in the slice's FluentValidation `Validator` and check shape: required, length, format, range. They run before the handler, in `ValidationBehavior` (mediator) or `ValidationFilter` (none). Business rules stay in the entity, uniqueness in the database.
- Reads use `AsNoTracking()` and project straight into the response record.
- `TimeProvider` for time (`FakeTimeProvider` in tests). One `CurrentUser` class in `Infrastructure/Authentication/` reads claims; handlers take it as a dependency.

## Add only when

| Addition | Trigger | Until then |
| --- | --- | --- |
| Interface | a second implementation exists, or an external system needs a test fake | the concrete class |
| Repository, unit of work, `IApplicationDbContext` | not on top of EF Core | `AppDbContext` in the handler |
| Mapping library | not by default (AutoMapper 15+ is commercial) | `Select(o => new OrderResponse(...))` |
| Validator | the request has input rules | none |
| Mediator (CQRS messages, pipeline behaviors) | the owner asks for one, or handlers also run outside HTTP (jobs, consumers) and need the same validation or logging. MediatR 13+ needs a license key; the Community license is free under USD 5M revenue | the handler injected into the endpoint, `ValidationFilter` |
| Permissions (`module.action` claims) | roles grant different actions and the API issues its own tokens (another issuer: [.NET](../klynt%20Agent/stacks/dotnet/dotnet.md), Security) | `RequireAuthorization()` |
| Domain service | a rule spans several entities and belongs to none | a method on the entity |
| Domain events | a side effect must reach another feature without a direct reference | a direct call in the handler |
| Specification pattern | the same complex filter repeats across many slices | inline LINQ |
| Caching | a read is measured hot and every invalidating write is known | none |
| Separate projects (Clean Architecture) | two of: boundaries already eroded once with several developers; real invariants worth compiler protection; a second host reuses the application layer; an external requirement for visible layers | one project plus architecture tests |
| Modules, services, brokers, outbox | see [Architecture](ARCHITECTURE.md) and [Integration patterns](integration-patterns.md) | one deployable, in-process calls |

## Enforce it

Copy `Klynt Architecture/verification/templates/ArchitectureTests.example.cs` into the test project. It goes red when an endpoint or controller touches persistence, Domain references EF or ASP.NET, Infrastructure references a feature, a handler uses HTTP types or claims, or one slice uses another. See [Enforcement](verification/VERIFICATION.md).
