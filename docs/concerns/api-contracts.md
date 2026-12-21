# API contracts

The HTTP contract between an API and its clients: paths, JSON, lists, IDs, versions, status codes and errors. Sign-in from a browser, CORS and web security: [Web](../stacks/frontend/web.md).

- Paths are plural kebab-case nouns: `/api/orders/{id}`, `/api/purchase-orders`. A use case that is not plain CRUD is a sub-resource named after it: `POST /api/orders/{id}/cancel`.
- JSON in camelCase; enums as strings (`JsonStringEnumConverter`); timestamps as ISO 8601 in UTC (`2026-12-07T08:30:00Z`), calendar dates as `yyyy-MM-dd`.
- Lists return an object, `{ "items": [...], "totalCount": 120 }` or `{ "items": [...], "nextCursor": "..." }`, so fields can be added later. The server enforces a maximum page size.
- IDs are opaque strings to the client. A 64-bit integer goes out as a string: JavaScript numbers lose precision past 2^53.
- The server calculates money and totals; the client displays them.
- Retried writes that create or pay accept an `Idempotency-Key` header ([Integration patterns](../architecture/patterns/integration.md)).
- The OpenAPI document generated from the code is the contract; frontend request and response types follow it.
- Additive changes (new field, new endpoint) are not breaking, and clients ignore unknown fields. Add a version (`/api/v2/...`) only for a breaking change to a client you do not deploy together with the API.

| Outcome | Status |
| --- | --- |
| Created | 201 with `Location` |
| Done, nothing to return | 204 |
| Input invalid | 400 ProblemDetails with `errors` per field |
| Not signed in | 401 |
| Signed in, not allowed | 403; 404 when the record belongs to someone else |
| Not found | 404 |
| Duplicate, stale version, wrong state | 409 |

Errors are ProblemDetails with a stable `code` extension (`Orders.AlreadyCancelled`). Clients branch on `code` and `status`, never on `detail` text. `templates/dotnet/ResultHttp.example.cs` maps results onto these statuses.
