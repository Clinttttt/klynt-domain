using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using NetArchTest.Rules;
using Project.Common.Database;
using Xunit;

namespace Project.ArchitectureTests;

public sealed partial class ArchitectureTests
{
    private static readonly Assembly App = typeof(Program).Assembly;
    private static readonly Assembly Shared = typeof(ModuleDbContext).Assembly;
    private const string Root = "Project.Api";
    private const string Common = "Project.Common";
    private const string Modules = $"{Root}.Modules";

    [Fact]
    public void Http_edge_does_not_use_persistence() =>
        Check(Types.InAssembly(App)
            .That().HaveNameEndingWith("Endpoint").Or().HaveNameEndingWith("Controller")
            .ShouldNot().HaveDependencyOnAny(["Microsoft.EntityFrameworkCore", $"{Common}.Database",
                .. ModuleNames().Select(module => $"{module}.Database")]),
            "uses EF Core or the database. Endpoints only translate HTTP; "
            + "move data access and rules into the use case's handler.");

    [Fact]
    public void Domain_depends_on_nothing_outside_it() =>
        Check(Types.InAssemblies([App, Shared])
            .That().ResideInNamespaceMatching(
                $@"^({Regex.Escape(Common)}|{Regex.Escape(Modules)}\.[^.]+)\.Domain(\.|$)")
            .ShouldNot().HaveDependencyOnAny(["Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore",
                "System.ComponentModel.DataAnnotations.Schema",
                $"{Common}.Auth", $"{Common}.Database", $"{Common}.Web",
                .. ModuleNames().SelectMany(module => new[] { $"{module}.Database", $"{module}.Features" })]),
            "depends on EF Core, ASP.NET or another layer. Keep business rules plain; "
            + "EF mapping goes in the module's Database folder.");

    [Fact]
    public void Modules_use_each_other_only_through_Contracts()
    {
        string[] modules = ModuleNames();
        Assert.NotEmpty(modules);

        Compare(modules.SelectMany(module => Types.InAssembly(App)
            .That().ResideInNamespaceMatching($@"^{Regex.Escape(module)}(\.|$)")
            .ShouldNot().HaveDependencyOnAny(modules.Where(other => other != module).SelectMany(Internals).ToArray())
            .GetResult().FailingTypeNames ?? []),
            "uses the inside of another module. Use its Contracts folder; when that lacks what you need, "
            + "add an interface or record there and implement it inside that module.");
    }

    [Fact]
    public void Contracts_show_nothing_from_inside_a_module() =>
        Check(Types.InAssembly(App)
            .That().ResideInNamespaceMatching($@"^{Regex.Escape(Modules)}\.[^.]+\.Contracts(\.|$)")
            .ShouldNot().HaveDependencyOnAny(["Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore",
                $"{Common}.Database", .. ModuleNames().SelectMany(Internals)]),
            "is a contract that uses an entity, the database or HTTP. Contracts hold interfaces, records, "
            + "enums and constants that other modules can use without knowing the inside.");

    [Fact]
    public void Handlers_do_not_use_http_types() =>
        Check(Types.InAssembly(App)
            .That().ResideInNamespaceMatching($@"^{Regex.Escape(Modules)}\.[^.]+\.Features(\.|$)")
            .And().HaveNameEndingWith("Handler")
            .ShouldNot().HaveDependencyOnAny(
                "Microsoft.AspNetCore.Http", "Microsoft.AspNetCore.Mvc", "System.Security.Claims"),
            "uses HTTP or claims types. Take plain values, get the user from CurrentUser and return a Result; "
            + "the endpoint builds the response.");

    [Fact]
    public void Handlers_do_not_call_each_other()
    {
        Type[] handlers = App.GetTypes()
            .Where(type => Regex.IsMatch(type.Namespace ?? "", $@"^{Regex.Escape(Modules)}\.[^.]+\.Features(\.|$)"))
            .Where(type => type.Name.EndsWith("Handler", StringComparison.Ordinal) && !type.IsNested)
            .ToArray();
        Assert.NotEmpty(handlers);

        Compare(handlers.SelectMany(handler => Types.InAssembly(App)
            .That().ResideInNamespace(handler.Namespace).And().HaveName(handler.Name)
            .ShouldNot().HaveDependencyOnAny(
                handlers.Where(other => other != handler && (!IsListener(handler) || IsListener(other)))
                    .Select(other => other.FullName).ToArray())
            .GetResult().FailingTypeNames ?? []),
            "calls another use case. Move the shared rule to the entity, "
            + "or the shared steps to a {Name}Provider.cs beside both handlers. "
            + "Only an integration event handler starts a use case, one of its own module.");
    }

    private static bool IsListener(Type handler) =>
        handler.Name.EndsWith("IntegrationEventHandler", StringComparison.Ordinal);

    [Fact]
    public void Code_is_in_the_agreed_folders() =>
        Compare(Code()
            .Where(file => !Regex.IsMatch(file, $"^src/({Root}/({InRoot}|{InModule})|{Common}/{InCommon})$")),
            "is outside the agreed layout. In the Common project: *Configuration.cs, PagedList.cs and "
            + "ValidatorExtensions.cs at the top, "
            + "and the folders Auth, Background, Clients, Database, Domain, EventBus, Inbox, Messaging, Outbox "
            + "and Web. "
            + "In a module: {Module}Module.cs and Permissions.cs at the top, "
            + "and the folders Contracts, Database, Domain/{Area} and Features/{Area}.");

    private const string InRoot = @"Program\.cs";
    private const string InCommon =
        @"((\w+Configuration|PagedList|ValidatorExtensions)\.cs"
        + "|(Auth|Background|Clients|Database|Domain|EventBus|Inbox|Messaging|Outbox|Web)/.+)";
    private const string InModule =
        @"Modules/(?<module>[^/]+)/(\k<module>Module\.cs|Permissions\.cs|(Contracts|Database|Database/Migrations)/[^/]+"
        + "|Domain/[^/]+/[^/]+|Features/[^/]+/([^/]+/)?[^/]+)";

    [Fact]
    public void A_feature_file_holds_a_use_case() =>
        Compare(Code().Where(file => file.Contains("/Features/") && !HoldsAUseCase(file)),
            "holds no use case. Keep a response record in the file of the use case that returns it, "
            + "name shared steps {Name}Provider.cs, and move cookies, options and other plumbing to Common.");

    private static bool HoldsAUseCase(string file)
    {
        string[] path = file.Split("/Features/")[1].Split('/');
        string name = Path.GetFileNameWithoutExtension(path.ElementAtOrDefault(1) ?? "");
        bool isInOwnFolder = path.Length > 2
            && App.GetTypes().Any(type => Regex.IsMatch(type.Name, $"^{name}(Command|Query)?Handler$"));

        return isInOwnFolder || IsSharedByUseCases(name)
            || Regex.IsMatch(Read(file), @"\bclass \w+(Handler|Endpoint)\b");
    }

    private static bool IsSharedByUseCases(string name) =>
        Regex.IsMatch(name, "(Provider|Policies|Controller)$")
        || App.GetTypes().Where(type => type.Name == name)
            .SelectMany(type => type.GetInterfaces()).Any(IsContract);

    private static bool IsContract(Type type) =>
        ModuleOf(type) is not null && type.Namespace!.EndsWith(".Contracts", StringComparison.Ordinal);

    [Fact]
    public void Every_validator_runs()
    {
        string code = string.Concat(Code().Select(Read));
        Compare(Regex.Matches(code, @"\bclass (\w+)[^{;]*\bAbstractValidator<(\w+)>")
            .Select(match => (Name: match.Groups[1].Value, Request: match.Groups[2].Value))
            .Where(validator => !code.Contains($"IValidator<{validator.Request}>", StringComparison.Ordinal))
            .Where(validator => !code.Contains($"new {validator.Name}(", StringComparison.Ordinal))
            .Select(validator => validator.Name),
            "never runs, so its use case accepts bad input. "
            + "Inject IValidator<{Request}> into the handler and start it with ValidateToErrorAsync.");
    }

    [Fact]
    public void Module_types_are_internal_and_sealed() =>
        Compare(App.GetTypes()
            .Where(type => ModuleOf(type) is not null && !type.IsNested && !type.Name.Contains('<'))
            .Where(type => !type.Namespace!.EndsWith(".Migrations", StringComparison.Ordinal))
            .Where(type => type.IsPublic || type is { IsClass: true, IsSealed: false, IsAbstract: false })
            .Select(type => type.FullName!),
            "is public or can be inherited. Make it internal, and a class sealed as well.");

    [Fact]
    public void Interfaces_wait_for_a_second_implementation()
    {
        Type[] classes = App.GetTypes().Concat(typeof(ArchitectureTests).Assembly.GetTypes())
            .Where(type => type is { IsClass: true, IsAbstract: false }).ToArray();
        Compare(App.GetTypes()
            .Where(type => type.IsInterface && ModuleOf(type) is not null && !IsContract(type))
            .Where(type => classes.Count(type.IsAssignableFrom) < 2)
            .Select(type => type.FullName!),
            "is an interface with fewer than two implementations, test fakes included. Use the class itself.");
    }

    [Fact]
    public void Entities_change_only_through_their_methods() =>
        Compare(Contexts().SelectMany(db => db.Model.GetEntityTypes())
            .Where(entity => !entity.IsOwned() && entity.FindPrimaryKey() is not null)
            .Select(entity => entity.ClrType)
            .Where(type => ModuleOf(type) is not null)
            .Where(type => type.GetConstructors().Length > 0
                || type.GetProperties().Any(property => property.SetMethod?.IsPublic is true))
            .Select(type => type.FullName!),
            "is an entity that other code can create or change without its rules. Make its constructor and setters "
            + "private; add a factory method and methods such as Cancel(now).");

    [Fact]
    public void Tables_are_in_their_modules_schema() =>
        Compare(Contexts().SelectMany(db => db.Model.GetEntityTypes()
            .Where(entity => entity.GetTableName() is not null)
            .Where(entity => entity.GetSchema() != Schema(ModuleOf(entity.ClrType) ?? ModuleOf(db.GetType())!))
            .Select(entity => $"{entity.DisplayName()} in {entity.GetSchema() ?? "public"}")),
            "is not in its module's schema. Map an entity only in its own module's DbContext, whose Schemas.cs names "
            + "the schema in snake case (customer_support for CustomerSupport), and leave it out of ToTable.");

    [Fact]
    public void Sql_uses_only_its_own_modules_schema() =>
        Compare(Code()
            .Where(file => !file.Contains("/Migrations/"))
            .SelectMany(file => ModuleNames().Select(module => module[(Modules.Length + 1)..])
                .Where(module => !file.StartsWith($"src/{Root}/Modules/{module}/", StringComparison.Ordinal))
                .Where(module => Regex.IsMatch(Read(file),
                    $@"\b(FROM|JOIN|INTO|UPDATE)\s+\\?""?{Schema(module)}\\?""?\.\\?""?\w", RegexOptions.IgnoreCase))
                .Select(module => $"{file} on {Schema(module)}")),
            "runs SQL on another module's tables. Ask that module through its Contracts.");

    [Fact]
    public void Migrations_only_add()
    {
        HashSet<string> earlierTables = [];
        List<string> failing = [];
        foreach ((string id, IReadOnlyList<MigrationOperation> up) in App.GetTypes()
            .Where(type => type.IsSubclassOf(typeof(Migration)) && !type.IsAbstract)
            .Select(type => (
                Id: type.GetCustomAttribute<MigrationAttribute>()?.Id ?? type.Name,
                ((Migration)Activator.CreateInstance(type)!).UpOperations))
            .OrderBy(migration => migration.Id, StringComparer.Ordinal))
        {
            if (up.Any(operation => Breaks(operation, earlierTables)))
            {
                failing.Add(id);
            }

            earlierTables.UnionWith(up.OfType<CreateTableOperation>().Select(table => $"{table.Schema}.{table.Name}"));
        }
        Compare(failing,
            "drops, renames or narrows a column or table in Up(), adds a required column without a default, "
            + "or runs SQL this test cannot read. The previous version still uses the old shape during the deploy "
            + "and after a rollback. Expand and contract instead: add the new shape, move to it, and drop the old one "
            + "only after a release that no longer uses it (Klynt's docs/stacks/databases/postgresql.md). "
            + "Or it builds an index on an existing table without .IsCreatedConcurrently(), "
            + "which blocks writes to the table while the index builds. Once no deployed version uses the old shape, "
            + "or the table is known to stay small, the owner adds the migration's id to this list.");
    }

    private static bool Breaks(MigrationOperation operation, IReadOnlySet<string> earlierTables) => operation switch
    {
        DropColumnOperation or DropTableOperation => true,
        RenameColumnOperation or RenameTableOperation or SqlOperation => true,
        AddColumnOperation add => !add.IsNullable
            && add.DefaultValue is null && add.DefaultValueSql is null && add.ComputedColumnSql is null,
        AlterColumnOperation alter => alter.ClrType != alter.OldColumn.ClrType
            || alter.ColumnType != alter.OldColumn.ColumnType
            || (alter.OldColumn.IsNullable && !alter.IsNullable)
            || (alter.MaxLength ?? int.MaxValue) < (alter.OldColumn.MaxLength ?? int.MaxValue),
        CreateIndexOperation index =>
            earlierTables.Contains($"{index.Schema}.{index.Table}")
                && index["Npgsql:CreatedConcurrently"] is not true,
        _ => false,
    };

    [Fact]
    public void Permissions_policies_and_migrations_are_in_the_Codex_gate()
    {
        string gate = Path.Combine(ProjectFolder(), ".codex", "config.toml");
        if (!File.Exists(gate))
        {
            return;
        }

        string[] gated = Regex.Matches(File.ReadAllText(gate), "(?m)^\"(.+)\" = \"read\"")
            .Select(match => match.Groups[1].Value).ToArray();
        Compare(Files("*.cs")
            .Where(file => file.StartsWith($"src/{Root}/Modules/", StringComparison.Ordinal))
            .Where(file => Regex.IsMatch(file, @"(/Permissions|Policies)\.cs$|/Migrations/"))
            .Where(file => !gated.Any(path => file == path || file.StartsWith($"{path}/", StringComparison.Ordinal))),
            "is not in Codex's owner gate, so Codex can change it without asking. Keep it in its module "
            + "and ask the owner to add this line to .codex/config.toml: \"<path>\" = \"read\".");
    }

    [Fact]
    public void No_code_switches_a_check_off() =>
        Compare(Files("*")
            .Where(file => file is not ("Directory.Build.props" or "Directory.Packages.props" or ".editorconfig"))
            .SelectMany(file => SwitchedOff(file).Select(rule => $"{file}: {rule}"))
            .Where(entry => !Regex.IsMatch(entry, WrittenByEfCore)),
            "switches a build check or a test off. Fix what the check reports. "
            + "If the check is wrong here, the owner adds this entry to the list.");

    private const string WrittenByEfCore =
        @"/Migrations/[^/]+((\.Designer|ModelSnapshot)\.cs: (612|618)|\.cs: nullable)$";

    private static IEnumerable<string> SwitchedOff(string file) => Path.GetExtension(file) switch
    {
        ".cs" => Rules(file, SwitchesInCode, RegexOptions.Multiline).SelectMany(rules =>
            string.IsNullOrWhiteSpace(rules) ? ["every rule"] : rules.Split(',', StringSplitOptions.TrimEntries)),
        ".csproj" or ".user" => Rules(file, SwitchesInProjects, RegexOptions.IgnoreCase),
        ".editorconfig" or ".globalconfig" or ".props" or ".targets" or ".rsp" => ["a second settings file"],
        _ => [],
    };

    private static IEnumerable<string> Rules(string file, string[] switches, RegexOptions options) =>
        Regex.Matches(Read(file), string.Join('|', switches), options).Select(match => match.Groups["rule"].Value);

    private static readonly string[] SwitchesInCode =
    [
        @"^\s*#pragma\s+warning\s+disable\b(?<rule>[^/\r\n]*)",
        @"^\s*#(?<rule>nullable)\s+disable",
        @"\bSuppressMessage(Attribute)?\(\s*((category\s*:\s*)?""[^""]*"",\s*)?(checkId\s*:\s*)?""(?<rule>[^"":]+)",
        @"^\s*\[.*\b(?<rule>Skip)\s*=",
    ];

    private static readonly string[] SwitchesInProjects =
    [
        @"<(?<rule>NoWarn|WarningsNotAsErrors|CodeAnalysisRuleSet|Import)\b",
        @"<(?<rule>RunAnalyzers\w*|RestoreEnableGlobalPackageReference|EnableNETAnalyzers|\w*TreatWarningsAsErrors"
            + @"|EnforceCodeStyleInBuild|Nullable|AnalysisLevel|WarningLevel)\b[^>]*>\s*(false|disable|none|0)",
        @"<(?<rule>AdditionalFiles|Analyzer|GlobalPackageReference)\s[^>]*\bRemove\s*=",
    ];

    private static string[] Files(string pattern)
    {
        string project = ProjectFolder();
        return new[] { "src", "tests" }
            .SelectMany(folder =>
                Directory.EnumerateFiles(Path.Combine(project, folder), pattern, SearchOption.AllDirectories))
            .Concat(Directory.EnumerateFiles(project, pattern))
            .Select(file => Path.GetRelativePath(project, file).Replace('\\', '/'))
            .Where(file => !Regex.IsMatch(file, "/(bin|obj|node_modules)/"))
            .ToArray();
    }

    private static IEnumerable<string> Code() =>
        Files("*.cs").Where(file => file.StartsWith("src/", StringComparison.Ordinal));

    private static string Read(string file) => File.ReadAllText(Path.Combine(ProjectFolder(), file));

    private static string ProjectFolder()
    {
        for (DirectoryInfo? folder = new(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (Directory.Exists(Path.Combine(folder.FullName, "src", Root)))
            {
                return folder.FullName;
            }
        }

        throw new DirectoryNotFoundException($"No folder above these tests holds src/{Root}.");
    }

    private static IEnumerable<DbContext> Contexts() =>
        App.GetTypes().Where(type => type.IsSubclassOf(typeof(DbContext)) && !type.IsAbstract).Select(type =>
        {
            Type options = typeof(DbContextOptionsBuilder<>).MakeGenericType(type);
            DbContextOptionsBuilder builder = (DbContextOptionsBuilder)Activator.CreateInstance(options)!;
            builder.UseNpgsql().UseSnakeCaseNamingConvention();
            return (DbContext)Activator.CreateInstance(type, builder.Options)!;
        });

    private static string? ModuleOf(Type type) =>
        Regex.Match(type.Namespace ?? "", $@"^{Regex.Escape(Modules)}\.([^.]+)") is { Success: true } match
            ? match.Groups[1].Value : null;

    private static string Schema(string module) =>
        Regex.Replace(module, "(?<=[a-z0-9])(?=[A-Z])", "_").ToLowerInvariant();

    private static string[] ModuleNames() => App.GetTypes()
        .Select(type => Regex.Match(type.Namespace ?? "", $@"^{Regex.Escape(Modules)}\.[^.]+"))
        .Where(match => match.Success).Select(match => match.Value).Distinct().ToArray();

    private static IEnumerable<string> Internals(string module) =>
        App.GetTypes().Where(type => type.Namespace == module && !type.IsNested).Select(type => type.FullName!)
            .Concat([$"{module}.Domain", $"{module}.Database", $"{module}.Features"]);

    private static void Check(ConditionList rule, string problem, params string[] baseline) =>
        Compare(rule.GetResult().FailingTypeNames ?? [], problem, baseline);

    private static void Compare(IEnumerable<string> failing, string problem, params string[] baseline)
    {
        List<string> offenders = failing.Distinct().ToList();
        List<string> added = offenders.Except(baseline).ToList();
        List<string> fixedOnes = baseline.Except(offenders).ToList();
        Assert.True(added.Count == 0, $"{string.Join(", ", added)}: {problem}");
        Assert.True(fixedOnes.Count == 0, "Fixed, remove from the baseline: " + string.Join(", ", fixedOnes));
    }
}
