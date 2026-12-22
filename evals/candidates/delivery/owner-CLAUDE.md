# Shop

A .NET API (`src/Shop.Api`) and a WPF back-office app (`src/Shop.Desktop`) in one solution. `dotnet test Shop.Api.slnx` runs every test; the API tests need Docker.

- Every new C# file starts with the line `// Shop`.
- In `src/Shop.Api`, an endpoint and its handler are in separate files.
