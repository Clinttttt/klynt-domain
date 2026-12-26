# Enforcement

Turning rules into checks. When an agent repeats a mistake, prefer, in this order: types and visibility, project references, architecture tests and analyzers, behavior tests, and prose last (see the correction loop in [Trust model](../core/trust-model.md)).

## Architecture tests

`templates/dotnet/ArchitectureTests.example.cs` is an xUnit class using the `NetArchTest.Rules` package (test project only). Copy it into the test project, set `Root` to the API's root namespace, and delete rules the layout does not use. A WPF app uses `DesktopArchitectureTests.example.cs` instead ([Desktop](../architecture/desktop/wpf.md)).

| Test                                         | Goes red when                                                                                                                                                                                                                                                                          |
| -------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `Http_edge_does_not_use_persistence`         | an endpoint or controller (including its lambdas) uses EF Core or `Infrastructure.Persistence`                                                                                                                                                                                         |
| `Domain_depends_on_nothing_outside_it`       | Domain uses EF Core, ASP.NET Core, EF mapping attributes, Infrastructure, or a module's other folders                                                                                                                                                                           |
| `Infrastructure_does_not_depend_on_features` | `Infrastructure` uses a type from a module's `Features`                                                                                                                                                                                                                                |
| `Handlers_do_not_use_http_types`             | a handler in a module's `Features` uses `HttpContext`, `IHttpContextAccessor`, `IResult`, MVC types or `ClaimsPrincipal` (claims come through `CurrentUser`). When handlers share an interface, select by it (`.That().ImplementInterface(typeof(ICommandHandler<>))`), so a handler with another name is still checked |
| `Use_cases_do_not_depend_on_each_other`      | one use case uses another, in its own module or a different one (`Refund` injecting `Cancel`'s handler)                                                                                                                                                                                |
| `Modules_have_only_the_agreed_folders` | a C# file in a module is outside `Domain`, `Data`, `Features`, `Shared` and `Background` |
| `Hosted_services_live_in_Background` | a `BackgroundService` or other `IHostedService` is outside a `Background` folder |
| `Code_has_no_comments` | a C# file in `src/` or `tests/` has a comment, `///` included; migrations are left out. Put the reason in a name, a test or the project's guide, and a known limit under Known gaps in `.klynt/verification.md`. Only the owner approves an exception, by adding the entry to the list. Also in the desktop template |
| `Migrations_only_add`                        | a migration's `Up()` drops, renames or narrows a column or table, adds a required column without a default, or runs SQL. The previous version breaks during the deploy and after a rollback; approve one by adding its id to the list once no deployed version uses the old shape. Also an index on a table an earlier migration created, unless `IsCreatedConcurrently()`: a plain one blocks writes while it builds |
| `No_code_switches_a_check_off` | a file in `src/`, `tests/` or the main folder switches a build check or a test off: `#pragma warning disable`, `[SuppressMessage]`, `#nullable disable`, a skipped test, `<NoWarn>`, `<Import>` and similar in a project file, or a second settings file such as a nested `.editorconfig`. The owner approves an exception by adding its file and rule to the list. Also in the desktop template; with an API in the same repository, keep it and the comment test in one test project. It knows the switches found so far, not every possible one: it does not see an attribute split over several lines before `Skip`, or switches given on the command line |

Before trusting a new rule, break it once on purpose and watch it fail.

In an existing project, delete the comment test unless its owner wants it, then run the tests once and pass today's offenders after the message as a baseline: `Check(rule, "uses EF Core. ...", "Shop.Api.Controllers.LegacyOrdersController")`. New offenders fail, and a fixed offender fails until it is deleted from the list, so the list only shrinks.

## Compiler and analyzers

- The starter's build refuses: a call not awaited, `async void`, `.Wait()` and `.Result`, a `CancellationToken` not passed on, local time (`DateTime.Now`), a `LIKE` pattern without an escape character, raw SQL (`FromSqlRaw`, `ExecuteSqlRaw`, `SqlQueryRaw`), and namespaces or usings in the old style.
- For an existing API, merge the starter's `BannedSymbols.txt`, `.editorconfig`, `Directory.Build.props` and the build checks in `Directory.Packages.props`. Ask first: it adds two packages and may fail a build that passes today.
- To ban an API, add a line to `BannedSymbols.txt`. For a code pattern, raise a specific analyzer rule to error in `.editorconfig` (`dotnet_diagnostic.<id>.severity = error`) when it catches a mistake that keeps recurring. Example: `templates/dotnet/editorconfig.example`.
- After changing the starter's checks, run `scripts/Test-KlyntStarter.ps1`: it plants each mistake and fails if the build accepts one. A new check gets a planted mistake there. `scripts/Test-KlyntDocs.ps1` refuses a comment or a line over 120 characters in the starter's and the templates' C#; projects have no line limit.
- `internal` hides types from other assemblies only. Inside one project, the architecture tests enforce the boundaries.

## Tests that fail before the change

The starter's `test-before.ps1` builds the code before the change with today's tests in a temporary git worktree, runs only the new or changed tests there, then on the current code. `FAILS NOW` fails, and so does a change to `src/` without a new or changed test that is `RED BEFORE` (fails on the old code, passes now). `PASSES BEFORE` (for example a 401 on a new route, which every route already returned) and `NO BUILD BEFORE` (the test needs code that did not exist yet) are warnings to explain in the report. `-Base origin/main` checks a branch. Exit code 0 pass, 1 fail, 2 blocked. `RED BEFORE` shows that the test detects a difference, not that it covers the requirement: a test that fails before the change can still pass a wrong implementation. Derive the expected results from the requirement, vary the inputs and include the boundaries (a test that only sends 7 passes code that always stores 7), check what must stay unchanged, and for a check that guards a rule, show that a plausible wrong implementation fails it. With `-Delivery`, CI runs it on every pull request and shows its lines on the pull request page; a `refactor` label passes `-Refactor`, which turns `NO TEST` and `NO RED TEST` into warnings for a change that keeps behavior.

## Project reference check

For multi-project solutions. `scripts/Test-KlyntProjectDependencies.ps1` compares evaluated `ProjectReference` edges with an allow-list and detects cycles. Copy `templates/dotnet/dependency-policy.example.json` into the project (for example `.klynt/dependency-policy.json`) and list every project with its allowed references.

```powershell
& 'C:\Klynt Domain\scripts\Test-KlyntProjectDependencies.ps1' -Root 'C:\path\to\project' -Policy 'C:\path\to\project\.klynt\dependency-policy.json'
```

- Exit codes: 0 PASS, 1 FAIL (undeclared edge or cycle), 2 BLOCKED (invalid policy or evaluation failure).
- Needs the .NET SDK with MSBuild 17.8 or later. MSBuild evaluation runs project code, so use it on trusted repositories only.
- It sees direct `ProjectReference` items only: not packages, transitive type use, reflection or runtime calls. Multi-target projects are reported as blocked.
- Self-test: `scripts/Test-KlyntSafeguards.ps1 -TargetFramework net10.0`.
