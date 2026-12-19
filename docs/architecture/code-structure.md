# Code structure

Where code goes and when to add structure. Responsibilities per part: section 3 of the [Klynt skill](../../skill/engineering-judgment/SKILL.md). New API, sample use case, controllers, templates: [.NET API](dotnet-api.md).

## Existing projects

Keep the project's layout. Put new code in the part that owns it within that layout: in a controllers + services project the service method is the handler and the controller stays thin. Restructure only when asked.

## Placement rules

- Commands and queries carry plain values. The endpoint turns `HttpContext`, `ClaimsPrincipal` and `IFormFile` into those values.
- A module is a business area (Orders, Accounts). Its use cases are private to it; other modules may use its `Domain` entities, changing them only through their methods.
- Same steps with a different value is one use case: `ChangeRole`, not `MakeAdmin` and `MakeMember`. A new file needs different rules: `Cancel`, `Approve`.
- A use case never calls another one. Behavior two use cases share goes to the entity, a provider, or a domain event.
- A type or provider that one module uses lives at that module's root; it moves to `Infrastructure/` when a second module uses it.
- Entities inherit `BaseEntity` (`public Guid Id { get; private init; } = Guid.CreateVersion7();`), are created through a factory method that enforces invariants, and change state through methods. Time arrives as a parameter, stored as UTC. EF mapping lives in the module's `Data/`.
- Error codes live in one catalog per entity, next to it: `OrderErrors.NotFound(id)`, `OrderErrors.AlreadyCancelled`.
- Input rules live in the use case's FluentValidation `Validator` and check shape: required, length, format, range. They run before the handler, in `ValidationBehavior` (mediator) or `ValidationFilter` (none). Business rules stay in the entity, uniqueness in the database.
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
| Permissions (`module.action`) | roles grant different actions on several endpoints | `RequireAuthorization()`, or a policy naming the role |
| Changing roles in the app (one `ChangeRole` use case) | admins manage other people's roles. Only an admin may call it, nobody changes their own role, every change is logged | one line of SQL for the first admin ([.NET API](dotnet-api.md#sign-in)) |
| Domain service | a rule spans several entities and belongs to none | a method on the entity |
| Domain events | a side effect must reach another feature without a direct reference | a direct call in the handler |
| Specification pattern | the same complex filter repeats across many use cases | inline LINQ |
| Caching | a read is measured hot and every invalidating write is known | none |
| Separate projects (Clean Architecture) | two of: boundaries already eroded once with several developers; real invariants worth compiler protection; a second host reuses the application layer; an external requirement for visible layers | one project plus architecture tests |
| Module projects, services, brokers, outbox | see [Architecture](architecture.md) and [Integration patterns](integration-patterns.md) | one deployable, in-process calls |

## Enforce it

Copy `templates/dotnet/ArchitectureTests.example.cs` into the test project. It goes red when an endpoint or controller touches persistence, Domain references EF or ASP.NET, Infrastructure runs a use case, a handler uses HTTP types or claims, one use case uses another, or a migration drops, renames or narrows what the previous version still uses, or builds a plain index on an existing table. See [Enforcement](../verification.md).
