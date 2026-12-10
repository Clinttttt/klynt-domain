# Code structure

Where code goes and when to add structure. Responsibilities per part: section 3 of the [Klynt skill](../klynt%20Agent/integration/templates/engineering-judgment/SKILL.md). New API, sample use case, controllers, templates: [.NET API](dotnet-api.md).

## Existing projects

Keep the project's layout. Put new code in the part that owns it within that layout: in a controllers + services project the service method is the handler and the controller stays thin. Restructure only when asked.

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
