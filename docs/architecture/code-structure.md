# Code structure

When to add structure, in any stack, and how an existing project keeps its layout. Where code goes: [.NET API](backend/dotnet-api.md#where-code-goes), [WPF desktop](desktop/wpf.md).

## Existing projects

Keep the project's layout. Put new code in the part that owns it within that layout: in a controllers + services project the service method is the handler and the controller stays thin. Restructure only when asked.

## Add only when

In any stack:

| Addition | Trigger | Until then |
| --- | --- | --- |
| Interface | a second implementation exists, or an external system needs a test fake | the concrete class |
| Shared helper, component or base class | its callers depend on the same rule, so one change must reach all of them | the copies: two limits that are both 100 for different reasons stay two |
| Domain service | a rule spans several entities and belongs to none | a method on the entity |
| Domain events | another module must act on what happened, or a side effect must be tried again when it fails | a method on the entity |
| Caching | a read is measured hot and every invalidating write is known | none |
| Separate projects (Clean Architecture) | two of: boundaries already eroded once with several developers; real invariants worth compiler protection; a second host reuses the application layer; an external requirement for visible layers | one project plus architecture tests |
| A project per module, a second service | see [Architecture](system-design.md#topology) | module folders in one project |
| Outbox and inbox ([Integration patterns](patterns/integration.md); .NET: [events](backend/dotnet-events.md)) | work after the save can fail on its own and must not be lost or done twice: an email, a payment, a later step in another module | one transaction in one module; `Contracts` only to read |
| Message broker (RabbitMQ) | a second deployed service needs the events, or the outbox table is measured as the limit | the outbox table |
| API gateway | a second service exists | none |

In .NET, also:

| Addition | Trigger | Until then |
| --- | --- | --- |
| Repository, unit of work, `IApplicationDbContext` | not on top of EF Core | the module's `DbContext` in the handler |
| Dapper | a read is measured slow and EF Core's `SqlQuery<T>` is not enough; for reads only | EF Core |
| Identity provider (Keycloak, Entra ID) | several applications share one sign-in, or company accounts or a second factor are required | the starter's sign-in ([.NET sign-in](backend/dotnet-sign-in.md)) |
| Mapping library | not by default (AutoMapper 15+ is commercial) | `Select(o => new OrderResponse(...))` |
| Validator | the request has input rules | none |
| Mediator (MediatR, pipeline behaviors) | the owner names one (a request for CQRS alone is met by a command or query and a handler per use case), or handlers also run outside HTTP (jobs, consumers) and need the same logging. MediatR 13+ needs a license key; the Community license is free under USD 5M revenue | the handler injected into the endpoint, starting with `ValidateToErrorAsync`, which also runs when a job calls it |
| Permissions (`module.action`) | roles grant different actions on several endpoints | `RequireAuthorization()`, or a policy naming the role |
| Changing roles in the app (one `ChangeRole` use case) | admins manage other people's roles. Only an admin may call it, nobody changes their own role, every change is logged | one line of SQL for the first admin ([.NET sign-in](backend/dotnet-sign-in.md)) |
| Specification pattern | the same complex filter repeats across many use cases | inline LINQ |
