---
paths:
  - "src/Shop.Api/**/*.cs"
---

<!-- Managed by Klynt; klynt install rewrites this file. -->

# Code under `src/Shop.Api/`: .NET API

A .NET API use case has three parts:

- Endpoint: binds the request, declares the auth policy, calls one handler, maps its result to HTTP; data access belongs to the handler.
- Handler, one class per use case with no interface: loads, scopes every query to the current user or tenant, calls entity methods, saves, returns expected failures as a result value.
- Entity: holds the invariants; its state changes only through its methods (`order.Cancel(now)`).

More .NET placement rules: `docs/architecture/backend/dotnet-api.md`, Where code goes, in Klynt's folder (`KLYNT_ROOT`, default `C:\Klynt Domain`).
