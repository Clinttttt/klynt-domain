---
paths:
  - "src/Shop.Api/**/*.cs"
---

<!-- Managed by Klynt; klynt install rewrites this file. -->

# Code under `src/Shop.Api/`: .NET API

A .NET API use case has three parts:

- Endpoint: binds the request, declares the auth policy, calls one handler, maps its result to HTTP; data access belongs to the handler.
- Handler, one class per use case with no interface: loads, scopes every query to the current user or tenant, calls entity methods and passes on the result they return, saves only on success; not found is its own result value.
- Entity: holds and decides its invariants: a method that can refuse returns the broken rule as a result value (`order.Cancel(now)` returns `OrderErrors.AlreadyCancelled`), and its state changes only through its methods.

More .NET placement rules: Klynt's `docs/architecture/backend/dotnet-api.md`, Where code goes.
