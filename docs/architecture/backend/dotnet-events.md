# .NET events

How one module of a [.NET API](dotnet-api.md) acts on what happened in another, and how work runs without a request. A project has this code only when its `.klynt/modules.md` has an entry under "Tells others", "Listens to" or "Later work"; `Add-KlyntModule.ps1` puts it in `Project.Common`: `EventBus`, `Outbox`, `Inbox` and `Background`. The example to copy is `<KLYNT_ROOT>/starter/example`: an order waits for stock, Inventory answers.

## Which one

| Need | Use |
| --- | --- |
| Data of another module, now, to decide something | its interface in `Contracts/`, such as `ICatalogPublicApi`. These calls go one way: if Orders calls Catalog, Catalog never calls Orders |
| Another module must act on what happened here | an event |
| Two changes that must happen together | one transaction in one module. If they are in two modules, the split is wrong: ask the owner |
| An email, a file or a call to another system after a change | a domain event whose handler does it, so a failure is tried again |
| Something at a time, such as "give up after 15 minutes" | a `TimedJob` |

## The way of an event

1. An entity raises a domain event in the method that changes it: `Raise(new OrderPlacedDomainEvent(Id, lines))`.
2. `SaveChangesAsync` stores it in the module's `outbox_messages`, in the same transaction. No change without its event, no event without its change.
3. The background worker takes it from there and calls its one handler, which publishes the integration event for other modules.
4. Each listening module handles it once: its `inbox_messages` row and its work are one transaction.
5. When that changes an entity, its own event goes back the same way.

| File | Holds |
| --- | --- |
| `Domain/{Area}/OrderPlacedDomainEvent.cs` | the event inside the module, with `[EventName("orders.order-placed")]` |
| `Contracts/OrderPlacedIntegrationEvent.cs` | what other modules may know: ids and the values they need, no entity |
| the use case that causes it, `PlaceOrder.cs` | `OrderPlacedDomainEventHandler`: publishes the integration event once, with the domain event's `Id`; several items go in its list |
| the use case it starts, `Inventory/.../ReserveOrderStock.cs` | `OrderPlacedIntegrationEventHandler`: calls that use case's command handler |

`AddEvents` finds them at startup. The API does not start when a domain event has no name, no handler or two handlers.

## Rules

- The first module keeps a waiting state (`PendingStock`), the second can say no (`OrderStockRejected`), and a `TimedJob` ends the wait.
- Events can arrive late or in another order. A cancelled order stays cancelled when the stock answer comes later; a cancel that arrives before its order is stored, so the order then reserves nothing.
- A handler has no signed-in user: put the user's id in the event.
- Handlers and jobs return the `Result` of what they call. After a failed one or an exception, a job runs at its next time, and an event is tried again: 10 times, 30 seconds apart. Then it stays in the table, with an error in the log and a count in `events.given_up`. After the fix, within 7 days:

  ```sql
  UPDATE orders.outbox_messages SET attempts = 0, next_attempt_at = now() WHERE processed_at IS NULL AND attempts = 10;
  ```

- A stored name never changes, and a new field gets a default: events of the previous version are still in the table after a deploy. An older server leaves names it does not know for the newer one. Events finished before a new listener existed never reach it, and during a deploy the old server still finishes some. Once no old server runs, bring the new listener's data up to date one time.
- An email or a call to another system can happen twice when the server stops right after it. Send the event's `Id` as its idempotency key when the other side takes one.
- A `TimedJob` runs on every server. Take its rows with `FOR UPDATE SKIP LOCKED`, as `LockPendingAsync` does, so two servers never do the same one.
- Handled events are deleted after 7 days.
- `BackgroundWork:Paused` stops the worker and the jobs. `deploy.ps1 restore-test` sets it, so a restored copy sends nothing twice. A `BackgroundService` of your own does not read it: write a `TimedJob`.

## Tests

- After a request, `await api.WaitForEventsAsync()` waits until every event is handled, and fails with the error of one that failed. No delays.
- `await api.PublishAsync(new OrderPlacedIntegrationEvent(...))` starts a listener directly. Each listener gets three tests: its event, the same event twice, and the later event first.
- A listener that locks a row gets a fourth: 20 events at once, `Task.WhenAll` over `api.PublishAsync(...)`, as in the example's `InventoryTests`. Twenty requests at once do not test the lock: one server handles their events one by one, so that test passes without it, and a second server then sells too much.

## Later

A message broker (RabbitMQ) replaces the bus when a second service exists and must hear these events; outbox, inbox and handlers stay. Until then it is one more server to run.
