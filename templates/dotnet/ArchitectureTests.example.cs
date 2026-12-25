using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using NetArchTest.Rules;
using Xunit;

namespace Project.Api.Tests.Architecture;

// Architecture tests: the build goes red when code lands in the wrong place, or a migration could break the previous version.
// Needs the NetArchTest.Rules package. Copy into the test project, set Root, delete rules your layout does not use.
// Each rule's message says what is wrong and where the code belongs; the agent reads it when the test fails.
// Existing project: run once, then pass today's offenders to Check after the message as a baseline, e.g.
//   Check(rule, "uses EF Core or persistence. ...", "Project.Api.Controllers.LegacyOrdersController");
// New offenders fail; a baselined offender that gets fixed fails until you delete it from the list.
public sealed class StructureTests
{
    private static readonly Assembly App = typeof(Program).Assembly;
    private const string Root = "Project.Api";
    private const string Modules = $"{Root}.Modules"; // {Root}.Modules.{Module}.Domain, .Data and .Features.{UseCase}

    [Fact]
    public void Http_edge_does_not_use_persistence() =>
        Check(Types.InAssembly(App)
            .That().HaveNameEndingWith("Endpoint").Or().HaveNameEndingWith("Controller")
            .ShouldNot().HaveDependencyOnAny("Microsoft.EntityFrameworkCore", $"{Root}.Infrastructure.Persistence"),
            "uses EF Core or persistence. Endpoints only translate HTTP; move data access and rules into the use case's handler.");

    [Fact]
    public void Domain_depends_on_nothing_outside_it() =>
        Check(Types.InAssembly(App)
            .That().ResideInNamespaceMatching($@"^{Regex.Escape(Root)}\.(Modules\.[^.]+\.)?Domain(\.|$)")
            .ShouldNot().HaveDependencyOnAny(["Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore",
                "System.ComponentModel.DataAnnotations.Schema", $"{Root}.Infrastructure", .. InModules("Data"), .. InModules("Features")]),
            "depends on EF Core, ASP.NET or another layer. Keep business rules plain; EF mapping goes in the module's Data folder or Infrastructure.Persistence.");

    [Fact]
    public void Infrastructure_does_not_depend_on_features() =>
        Check(Types.InAssembly(App)
            .That().ResideInNamespace($"{Root}.Infrastructure")
            .ShouldNot().HaveDependencyOnAny(InModules("Features")),
            "runs a use case. Infrastructure may map a module's entities but never runs its use cases; call the use case from its endpoint.");

    [Fact]
    public void Handlers_do_not_use_http_types() =>
        Check(Types.InAssembly(App)
            // Handlers that implement a shared interface: select by it instead, so a handler with another name is still checked:
            // .That().ImplementInterface(typeof(ICommandHandler<>))
            .That().ResideInNamespaceMatching($@"^{Regex.Escape(Modules)}\.[^.]+\.Features\.").And().HaveNameEndingWith("Handler")
            .ShouldNot().HaveDependencyOnAny("Microsoft.AspNetCore.Http", "Microsoft.AspNetCore.Mvc", "System.Security.Claims"),
            "uses HTTP or claims types. Take plain values, get the user from CurrentUser and return a Result; the endpoint builds the response.");

    [Fact]
    public void Use_cases_do_not_depend_on_each_other()
    {
        var useCases = Namespaces($@"^{Regex.Escape(Modules)}\.[^.]+\.Features\.[^.]+");
        Assert.NotEmpty(useCases);

        Compare(useCases.SelectMany(useCase => Types.InAssembly(App)
            .That().ResideInNamespaceMatching($@"^{Regex.Escape(useCase)}(\.|$)")
            .ShouldNot().HaveDependencyOnAny(useCases.Where(other => other != useCase).ToArray())
            .GetResult().FailingTypeNames ?? []),
            "uses another use case. Move the shared code to the module's root, next to Domain and Data.");
    }

    [Fact]
    public void Migrations_only_add()
    {
        var earlierTables = new HashSet<string>();
        var failing = new List<string>();
        foreach (var (id, up) in App.GetTypes()
            .Where(type => type.IsSubclassOf(typeof(Migration)) && !type.IsAbstract)
            .Select(type => (Id: type.GetCustomAttribute<MigrationAttribute>()?.Id ?? type.Name, ((Migration)Activator.CreateInstance(type)!).UpOperations))
            .OrderBy(migration => migration.Id, StringComparer.Ordinal))
        {
            if (up.Any(operation => Breaks(operation, earlierTables))) failing.Add(id);
            earlierTables.UnionWith(up.OfType<CreateTableOperation>().Select(table => table.Name));
        }
        Compare(failing,
            "drops, renames or narrows a column or table in Up(), adds a required column without a default, or runs SQL this test cannot read. "
            + "The previous version still uses the old shape during the deploy and after a rollback. Expand and contract instead: add the new shape, move to it, "
            + "and drop the old one only after a release that no longer uses it (Klynt's docs/stacks/databases/postgresql.md). "
            + "Or it builds an index on an existing table without .IsCreatedConcurrently(), which blocks writes to the table while the index builds. "
            + "Once no deployed version uses the old shape, or the table is known to stay small, the owner adds the migration's id to this list.");
    }

    private static bool Breaks(MigrationOperation operation, IReadOnlySet<string> earlierTables) => operation switch
    {
        DropColumnOperation or DropTableOperation or RenameColumnOperation or RenameTableOperation or SqlOperation => true,
        AddColumnOperation add => !add.IsNullable && add.DefaultValue is null && add.DefaultValueSql is null && add.ComputedColumnSql is null,
        AlterColumnOperation alter => alter.ClrType != alter.OldColumn.ClrType || alter.ColumnType != alter.OldColumn.ColumnType
            || (alter.OldColumn.IsNullable && !alter.IsNullable) || (alter.MaxLength ?? int.MaxValue) < (alter.OldColumn.MaxLength ?? int.MaxValue),
        CreateIndexOperation index => earlierTables.Contains(index.Table) && index["Npgsql:CreatedConcurrently"] is not true,   // Npgsql's annotation; its constant is internal
        _ => false,
    };

    // Codex's owner gate (.codex/config.toml) takes no wildcards, so a new policies file is unprotected until its name is added. Without that gate, this passes.
    [Fact]
    public void Policies_files_are_in_the_Codex_gate()
    {
        var project = new DirectoryInfo(AppContext.BaseDirectory);
        while (project is not null && !Directory.Exists(Path.Combine(project.FullName, "src", Root, "Modules"))) project = project.Parent;
        if (project is null || !File.Exists(Path.Combine(project.FullName, ".codex", "config.toml"))) return;

        var gated = Regex.Matches(File.ReadAllText(Path.Combine(project.FullName, ".codex", "config.toml")), "(?m)^\"(.+)\" = \"read\"")
            .Select(match => match.Groups[1].Value).ToArray();
        Compare(Directory.EnumerateFiles(Path.Combine(project.FullName, "src", Root, "Modules"), "*Policies.cs", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(project.FullName, file).Replace('\\', '/'))
            .Where(file => !gated.Any(path => file == path || file.StartsWith($"{path}/", StringComparison.Ordinal))),
            "is not in Codex's owner gate, so Codex can change it without asking. The owner adds it to .codex/config.toml: \"<path>\" = \"read\".");
    }

    // A check switched off where the code is written leaves no trace in the build.
    [Fact]
    public void No_code_switches_a_check_off()
    {
        var project = new DirectoryInfo(AppContext.BaseDirectory);
        while (project is not null && !Directory.Exists(Path.Combine(project.FullName, "src", Root))) project = project.Parent;
        Assert.NotNull(project);
        Compare(new[] { "src", "tests" }
            .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(project.FullName, folder), "*", SearchOption.AllDirectories))
            .Concat(Directory.EnumerateFiles(project.FullName))
            .Select(file => Path.GetRelativePath(project.FullName, file).Replace('\\', '/'))
            .Where(file => !Regex.IsMatch(file, "/(bin|obj|node_modules)/|^(Directory\\.(Build|Packages)\\.props|\\.editorconfig)$"))
            .SelectMany(file => SwitchedOff(Path.Combine(project.FullName, file)).Select(rule => $"{file}: {rule}"))
            // EF Core writes these itself: warnings in the designer files and the snapshot, #nullable disable in every migration.
            .Where(entry => !Regex.IsMatch(entry, @"/Migrations/[^/]+((\.Designer|ModelSnapshot)\.cs: (612|618)|\.cs: nullable)$")),
            "switches a build check or a test off. Fix what the check reports. If the check is wrong here, the owner adds this entry to the list.");
    }

    private static IEnumerable<string> SwitchedOff(string file) => Path.GetExtension(file) switch
    {
        ".cs" => Regex.Matches(File.ReadAllText(file),
                @"(?m)^\s*#pragma\s+warning\s+disable\b(?<rule>[^/\r\n]*)|^\s*#(?<rule>nullable)\s+disable|\bSuppressMessage(Attribute)?\(\s*((category\s*:\s*)?""[^""]*"",\s*)?(checkId\s*:\s*)?""(?<rule>[^"":]+)|^\s*\[.*\b(?<rule>Skip)\s*=")
            .SelectMany(match => match.Groups["rule"].Value is var rules && string.IsNullOrWhiteSpace(rules) ? ["every rule"] : rules.Split(',', StringSplitOptions.TrimEntries)),
        ".csproj" or ".user" => Regex.Matches(File.ReadAllText(file),
                @"<(?<rule>NoWarn|WarningsNotAsErrors|CodeAnalysisRuleSet|Import)\b|<(?<rule>RunAnalyzers\w*|RestoreEnableGlobalPackageReference|EnableNETAnalyzers|\w*TreatWarningsAsErrors|EnforceCodeStyleInBuild|Nullable|AnalysisLevel|WarningLevel)\b[^>]*>\s*(false|disable|none|0)|<(?<rule>AdditionalFiles|Analyzer|GlobalPackageReference)\s[^>]*\bRemove\s*=", RegexOptions.IgnoreCase)
            .Select(match => match.Groups["rule"].Value),
        ".editorconfig" or ".globalconfig" or ".props" or ".targets" or ".rsp" => ["a second settings file"],
        _ => [],
    };

    private static string[] InModules(string part) =>
        Namespaces($@"^{Regex.Escape(Modules)}\.[^.]+").Select(module => $"{module}.{part}").ToArray();

    private static string[] Namespaces(string pattern) => App.GetTypes()
        .Select(type => Regex.Match(type.Namespace ?? "", pattern))
        .Where(match => match.Success).Select(match => match.Value).Distinct().ToArray();

    private static void Check(ConditionList rule, string problem, params string[] baseline) =>
        Compare(rule.GetResult().FailingTypeNames ?? [], problem, baseline);

    private static void Compare(IEnumerable<string> failing, string problem, params string[] baseline)
    {
        var offenders = failing.Distinct().ToList();
        var added = offenders.Except(baseline).ToList();
        var fixedOnes = baseline.Except(offenders).ToList();
        Assert.True(added.Count == 0, $"{string.Join(", ", added)}: {problem}");
        Assert.True(fixedOnes.Count == 0, "Fixed, remove from the baseline: " + string.Join(", ", fixedOnes));
    }
}
