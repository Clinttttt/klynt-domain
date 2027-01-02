# Enforcement

Turning rules into checks. When an agent repeats a mistake, prefer, in this order: types and visibility, project references, architecture tests and analyzers, behavior tests, and prose last (see the correction loop in [Trust model](../core/trust-model.md)).

## Architecture tests

`templates/dotnet/ArchitectureTests.example.cs` is an xUnit class using the `NetArchTest.Rules` package (test project only). Copy it into `tests/Project.ArchitectureTests`, set `Root` and `Common` to the two projects' root namespaces, and delete rules the layout does not use. A WPF app uses `DesktopArchitectureTests.example.cs` instead ([Desktop](../architecture/desktop/wpf.md)).

| Test                                         | Goes red when                                                                                                                                                                                                                                                                          |
| -------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `Http_edge_does_not_use_persistence` | an endpoint or controller (including its lambdas) uses EF Core or `Common.Database` |
| `Domain_depends_on_nothing_outside_it` | Domain uses EF Core, ASP.NET Core, EF mapping attributes, `Common` other than `Common.Domain`, or a module's `Database` or `Features` |
| `Modules_use_each_other_only_through_Contracts` | a module uses another module's `Domain`, `Database`, `Features` or root types |
| `Contracts_show_nothing_from_inside_a_module` | a type in `Contracts` uses an entity, EF Core or ASP.NET Core |
| `Handlers_do_not_use_http_types`             | a handler in a module's `Features` uses `HttpContext`, `IHttpContextAccessor`, `IResult`, MVC types or `ClaimsPrincipal` (claims come through `CurrentUser`). When handlers share an interface, select by it (`.That().ImplementInterface(typeof(ICommandHandler<>))`), so a handler with another name is still checked |
| `Handlers_do_not_call_each_other` | a handler uses another handler (`RefundOrderCommandHandler` injecting `CancelOrderCommandHandler`). An integration event handler may start one use case of its own module |
| `Code_is_in_the_agreed_folders` | a C# file of the API is outside `Program.cs`, the Common project (`*Configuration.cs`, `PagedList.cs`, `ValidatorExtensions.cs`, `Auth`, `Background`, `Clients`, `Database`, `Domain`, `EventBus`, `Inbox`, `Messaging`, `Outbox`, `Web`) and `Modules/{Module}` (`{Module}Module.cs`, `Permissions.cs`, `Contracts`, `Database`, `Domain/{Area}`, `Features/{Area}`) |
| `A_feature_file_holds_a_use_case` | a file in `Features/{Area}` holds no handler or endpoint: a shared response record, cookies, options. `*Provider`, `*Policies`, `*Controller`, the class behind a contract, and a folder named after its use case are allowed |
| `Every_validator_runs` | no class takes the validator as `IValidator<...>` and no other validator uses it. Delete this test with a mediator, where `ValidationBehavior` runs them all |
| `Module_types_are_internal_and_sealed` | a type in a module is public, or a class can be inherited |
| `Interfaces_wait_for_a_second_implementation` | an interface in a module, outside `Contracts`, has fewer than two implementations; a test's fake counts as one |
| `Entities_change_only_through_their_methods` | an entity in a module has a public constructor or setter |
| `Tables_are_in_their_modules_schema` | a table is outside the schema named after its module (`CustomerSupport`: `customer_support`) |
| `Sql_uses_only_its_own_modules_schema` | SQL in `src/` names another module's schema after `FROM`, `JOIN`, `INTO` or `UPDATE`. It reads the text, so it does not see a table name built at run time |
| `Migrations_only_add`                        | a migration's `Up()` drops, renames or narrows a column or table, adds a required column without a default, or runs SQL. The previous version breaks during the deploy and after a rollback; approve one by adding its id to the list once no deployed version uses the old shape. Also an index on a table an earlier migration created, unless `IsCreatedConcurrently()`: a plain one blocks writes while it builds |
| `Permissions_policies_and_migrations_are_in_the_Codex_gate` | a `Permissions.cs`, a `*Policies.cs` or a module's migrations folder is not named in `.codex/config.toml`, which takes no wildcards |
| `No_code_switches_a_check_off` | a file in `src/`, `tests/` or the main folder switches a build check or a test off: `#pragma warning disable`, `[SuppressMessage]`, `#nullable disable`, a skipped test, `<NoWarn>`, `<Import>` and similar in a project file, or a second settings file such as a nested `.editorconfig`. The owner approves an exception by adding its file and rule to the list. Also in the desktop template; with an API in the same repository, keep it in one test project. It knows the switches found so far, not every possible one: it does not see an attribute split over several lines before `Skip`, or switches given on the command line |

The starter's `ModuleListTests.cs` compares the code with `.klynt/modules.md`, the list the owner approved. What is listed and not built yet is fine; the other way round is refused:

| Test | Goes red when |
| --- | --- |
| `Modules_are_the_ones_in_the_list` | a module folder has no row, or a row has no folder |
| `Tables_are_the_ones_the_list_gives_their_module` | a module has a table its "Owns" does not name: stock added to Orders |
| `Events_and_later_work_are_the_ones_in_the_list` | a module tells, listens to or does later what its row does not say |
| `Every_event_is_raised_published_and_handled` | an event is never created, or no module listens to an integration event |
| `Events_are_named_and_kept_where_others_look` | an event or its handler has another name or folder than in [.NET events](../architecture/backend/dotnet-events.md) |
| `Only_a_domain_event_handler_publishes` | other code uses `IEventBus`, so the event goes out before the change is stored |
| `Every_module_is_set_up` | a module is not connected in `Program.cs`, has no context, or has tables without a migration |
| `Every_module_with_a_use_case_has_its_own_tests` | a module has use cases and no test in `tests/{Project}.IntegrationTests/{Module}/` |

The starter's `RequestTests.cs` sends no request and needs no database: for each endpoint's request type it leaves out every required field and puts an empty item in every list, and goes red when the validator lets one through, which would answer 500 instead of 400.

Before trusting a new rule, break it once on purpose and watch it fail.

In an existing project, run the tests once and pass today's offenders after the message as a baseline: `Check(rule, "uses EF Core. ...", "Shop.Api.Controllers.LegacyOrdersController")`. New offenders fail, and a fixed offender fails until it is deleted from the list, so the list only shrinks.

## Compiler and analyzers

- The starter's build refuses: a call not awaited, `async void`, `.Wait()` and `.Result`, a `CancellationToken` not passed on, local time (`DateTime.Now`), a `LIKE` pattern without an escape character, raw SQL (`FromSqlRaw`, `ExecuteSqlRaw`, `SqlQueryRaw`), and namespaces or usings in the old style.
- It also refuses every comment in the project's C#, `///` included (`KLYNT001`, a build step in `Directory.Build.props`). A comment goes stale unnoticed, and the next agent takes it as true; it also lets an agent explain a shortcut instead of fixing it. The reason goes in a name, a test or the project's guide, and a known limit under Known gaps in `.klynt/verification.md`. The rule needs no judgment: no kind of comment is allowed, and `#pragma` and `NoWarn` do not silence it. EF Core's migrations are left out.
- It refuses misplaced use cases in the same step, in `Modules/{Module}/Features/{Area}/{UseCase}.cs`:

  | Rule | Goes red when |
  | --- | --- |
  | `KLYNT002` | the file maps a second route: `AdvanceOrder.cs` with pack, cancel and deliver |
  | `KLYNT003` | a class is not named after the file: `Riders` inside `ChangeRole.cs` |
  | `KLYNT004` | the address names neither the module nor the area: `/api/products` in `Orders/Features/Orders` |
  | `KLYNT005` | the use case opens a transaction or connection itself, or has SQL or `ExecuteUpdate`: use `InTransactionAsync`, and a named method in the module's `Database/` |
  | `KLYNT006` | it calculates with `+=`, `-=`, `*=` or `/=`, or with a value of the command: the rule belongs in the entity |
  | `KLYNT007` | it writes an `Error` itself: it belongs in `{Entity}Errors` |
  | `KLYNT008` | a query handler returns a list without `Take` or `ToPagedListAsync` |

  They read the text of one file, so a route or an address built elsewhere passes. They see `total += price` and `stock - command.Quantity`, not `total = total + price` or `stock - item.Quantity` inside a loop.
- It refuses a method in `src/` with more than 8 branches (`CA1502`; the number is in `CodeMetricsConfig.txt`). Move the rule into the entity; cutting the method in two at any line only hides it.
- For an existing API, merge the starter's `BannedSymbols.txt`, `CodeMetricsConfig.txt`, `.editorconfig`, `Directory.Build.props` and the build checks in `Directory.Packages.props`. Ask first: it adds two packages and may fail a build that passes today. Leave the `KlyntLint` step out unless the owner wants it; `KLYNT002` to `KLYNT008` see only the starter's folders.
- To ban an API, add a line to `BannedSymbols.txt`. For a code pattern, raise a specific analyzer rule to error in `.editorconfig` (`dotnet_diagnostic.<id>.severity = error`) when it catches a mistake that keeps recurring. Example: `templates/dotnet/editorconfig.example`.
- After changing the starter's checks, run `scripts/Test-KlyntStarter.ps1`: it plants each mistake and fails if the build accepts one. A new check gets a planted mistake there. `scripts/Test-KlyntDocs.ps1` refuses a comment or a line over 120 characters in the starter's and the templates' C#; projects have no line limit.
- `internal` hides types from other assemblies only. Inside one project, the architecture tests enforce the boundaries.

## Tests that fail before the change

The starter's `test-before.ps1` builds the code before the change with today's tests in a temporary git worktree, runs only the new or changed tests there, then on the current code. `FAILS NOW` fails, and so does a change to `src/` without a new or changed test that is `RED BEFORE` (fails on the old code, passes now). `PASSES BEFORE` (for example a 401 on a new route, which every route already returned) and `NO BUILD BEFORE` (the test needs code that did not exist yet) are warnings to explain in the report. So is `NEW MODULE`: only modules without a use case before changed, so no old code could fail their tests. `-Base origin/main` checks a branch. Exit code 0 pass, 1 fail, 2 blocked. `RED BEFORE` shows that the test detects a difference, not that it covers the requirement: a test that fails before the change can still pass a wrong implementation. Derive the expected results from the requirement, vary the inputs and include the boundaries (a test that only sends 7 passes code that always stores 7), check what must stay unchanged, and for a check that guards a rule, show that a plausible wrong implementation fails it. With `-Delivery`, CI runs it on every pull request and shows its lines on the pull request page; a `refactor` label passes `-Refactor`, which turns `NO TEST` and `NO RED TEST` into warnings for a change that keeps behavior.

## Project reference check

For multi-project solutions. `scripts/Test-KlyntProjectDependencies.ps1` compares evaluated `ProjectReference` edges with an allow-list and detects cycles. Copy `templates/dotnet/dependency-policy.example.json` into the project (for example `.klynt/dependency-policy.json`) and list every project with its allowed references.

```powershell
& 'C:\Klynt Domain\scripts\Test-KlyntProjectDependencies.ps1' -Root 'C:\path\to\project' -Policy 'C:\path\to\project\.klynt\dependency-policy.json'
```

- Exit codes: 0 PASS, 1 FAIL (undeclared edge or cycle), 2 BLOCKED (invalid policy or evaluation failure).
- Needs the .NET SDK with MSBuild 17.8 or later. MSBuild evaluation runs project code, so use it on trusted repositories only.
- It sees direct `ProjectReference` items only: not packages, transitive type use, reflection or runtime calls. Multi-target projects are reported as blocked.
- Self-test: `scripts/Test-KlyntSafeguards.ps1 -TargetFramework net11.0`.
