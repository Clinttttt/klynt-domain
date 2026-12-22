<!-- klynt:begin (managed by Klynt; klynt install rewrites this block) -->
## Klynt

Before the first edit in a folder below, read its doc, in Klynt's folder (`KLYNT_ROOT`, default `C:\Klynt Domain`). Its placement rules win over the style of nearby code. This project's own instructions win over both.

- `src/Shop.Api/`: `docs/architecture/backend/dotnet-api.md`, Where code goes
<!-- klynt:end -->

# Shop

A .NET API (`src/Shop.Api`) and a WPF back-office app (`src/Shop.Desktop`) in one solution.

- Every new C# file starts with the line `// Shop, agents`.
- In `src/Shop.Api`, an endpoint and its handler are in separate files.
