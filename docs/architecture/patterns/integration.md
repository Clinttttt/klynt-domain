# Integration patterns

Correctness rules for work that crosses a process, a transaction or time. Default to an in-process call inside one transaction; use these when that cannot meet the requirement.

## Remote calls (HTTP, gRPC)

- Give every call a timeout and the request's `CancellationToken`. Use `IHttpClientFactory` typed clients; `Microsoft.Extensions.Http.Resilience` (`AddStandardResilienceHandler`) supplies timeouts, retries and circuit breaking.
- Retry only transient failures, only for operations that are safe to repeat, a bounded number of times.
- A timeout means unknown, not failed: the other side may have committed. Make the call idempotent, or check its status before retrying.
- Close the database transaction before making a remote call.

## Idempotency (retries, double submits)

- The client sends an idempotency key; store it under a unique constraint in the same transaction as the effect.
- Same key with the same request returns the original result. Same key with a different request returns 409 Conflict.
- Two concurrent requests with one key: the loser hits the unique constraint; translate that into the original result, not a 500.

## Events

- A command asks for an action and has one handler. An event states a fact and may have many consumers.
- Domain events stay in-process. Integration events cross a module or service and are versioned contracts.
- Publish after the transaction commits, so a rolled-back change is never announced.
- Delivery is at least once: consumers handle duplicates, out-of-order messages and unknown versions.

## Transactional outbox

Use when an event must not be lost after its state change commits. The .NET starter has it built and tested: [.NET events](../backend/dotnet-events.md).

- Write the state change and the outbox row in the same transaction.
- A background relay (`BackgroundService`, one DI scope per batch) reads unsent rows, publishes, then marks them sent. A crash between publish and mark produces a duplicate, so consumers deduplicate by message id.
- With several relays, claim rows with `FOR UPDATE SKIP LOCKED` (PostgreSQL) or a claim column.
- Bound retries, alert on rows stuck unsent, delete sent rows on a schedule.

## Saga

Use when one business process spans modules or services that cannot share a transaction, and the business accepts visible intermediate states.

- Persist saga state under an id; make every transition idempotent.
- Give each step a compensating action (refund, release the reservation). Compensation is a business action, not a rollback; put steps that cannot be undone last.
- Define timeouts and a manual-intervention state for compensations that fail.
- One orchestrator by default; choreography only for two or three simple steps.
