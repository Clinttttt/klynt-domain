using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.Extensions.Hosting;
using NetArchTest.Rules;
using Xunit;

namespace Project.Api.Tests.Architecture;

public sealed class StructureTests
{
    private static readonly Assembly App = typeof(Program).Assembly;
    private const string Root = "Project.Api";
    private const string Modules = $"{Root}.Modules";

    [Fact]
    public void Http_edge_does_not_use_persistence() =>
        Check(Types.InAssembly(App)
            .That().HaveNameEndingWith("Endpoint").Or().HaveNameEndingWith("Controller")
            .ShouldNot().HaveDependencyOnAny("Microsoft.EntityFrameworkCore", $"{Root}.Infrastructure.Persistence"),
            "uses EF Core or persistence. Endpoints only translate HTTP; "
            + "move data access and rules into the use case's handler.");

    [Fact]
    public void Domain_depends_on_nothing_outside_it() =>
        Check(Types.InAssembly(App)
            .That().ResideInNamespaceMatching($@"^{Regex.Escape(Root)}\.(Modules\.[^.]+\.)?Domain(\.|$)")
            .ShouldNot().HaveDependencyOnAny(["Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore",
                "System.ComponentModel.DataAnnotations.Schema", $"{Root}.Infrastructure",
                .. InModules("Data", "Features", "Shared", "Background")]),
            "depends on EF Core, ASP.NET or another layer. Keep business rules plain; "
            + "EF mapping goes in the module's Data folder or Infrastructure.Persistence.");

    [Fact]
    public void Infrastructure_does_not_depend_on_features() =>
        Check(Types.InAssembly(App)
            .That().ResideInNamespace($"{Root}.Infrastructure")
            .ShouldNot().HaveDependencyOnAny(InModules("Features")),
            "runs a use case. Infrastructure may map a module's entities but never runs its use cases; "
            + "call the use case from its endpoint.");

    [Fact]
    public void Handlers_do_not_use_http_types() =>
        Check(Types.InAssembly(App)
            .That().ResideInNamespaceMatching($@"^{Regex.Escape(Modules)}\.[^.]+\.Features\.")
            .And().HaveNameEndingWith("Handler")
            .ShouldNot().HaveDependencyOnAny(
                "Microsoft.AspNetCore.Http", "Microsoft.AspNetCore.Mvc", "System.Security.Claims"),
            "uses HTTP or claims types. Take plain values, get the user from CurrentUser and return a Result; "
            + "the endpoint builds the response.");

    [Fact]
    public void Use_cases_do_not_depend_on_each_other()
    {
        var useCases = Namespaces($@"^{Regex.Escape(Modules)}\.[^.]+\.Features\.[^.]+");
        Assert.NotEmpty(useCases);

        Compare(useCases.SelectMany(useCase => Types.InAssembly(App)
            .That().ResideInNamespaceMatching($@"^{Regex.Escape(useCase)}(\.|$)")
            .ShouldNot().HaveDependencyOnAny(useCases.Where(other => other != useCase).ToArray())
            .GetResult().FailingTypeNames ?? []),
            "uses another use case. Move the shared code to the module's Shared folder.");
    }

    [Fact]
    public void Modules_have_only_the_agreed_folders() =>
        Compare(Files("*.cs")
            .Where(file => file.StartsWith($"src/{Root}/Modules/", StringComparison.Ordinal))
            .Where(file => !Regex.IsMatch(file,
                "/Modules/[^/]+/((Domain|Data|Shared|Background)/[^/]+|Features/([^/]+/)?[^/]+)$")),
            "is outside a module's five folders: Domain, Data, Features (one use case), "
            + "Shared (used by several use cases) and Background (what starts by itself).");

    [Fact]
    public void Hosted_services_live_in_Background() =>
        Compare(App.GetTypes()
            .Where(type => type.IsAssignableTo(typeof(IHostedService)))
            .Where(type => type.Namespace?.EndsWith(".Background", StringComparison.Ordinal) is not true)
            .Select(type => type.FullName!),
            "starts by itself. Move it to a Background folder; the work it starts stays in a use case.");

    [Fact]
    public void Migrations_only_add()
    {
        var earlierTables = new HashSet<string>();
        var failing = new List<string>();
        foreach (var (id, up) in App.GetTypes()
            .Where(type => type.IsSubclassOf(typeof(Migration)) && !type.IsAbstract)
            .Select(type => (
                Id: type.GetCustomAttribute<MigrationAttribute>()?.Id ?? type.Name,
                ((Migration)Activator.CreateInstance(type)!).UpOperations))
            .OrderBy(migration => migration.Id, StringComparer.Ordinal))
        {
            if (up.Any(operation => Breaks(operation, earlierTables))) failing.Add(id);
            earlierTables.UnionWith(up.OfType<CreateTableOperation>().Select(table => table.Name));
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
            earlierTables.Contains(index.Table) && index["Npgsql:CreatedConcurrently"] is not true,
        _ => false,
    };

    [Fact]
    public void Policies_files_are_in_the_Codex_gate()
    {
        var gate = Path.Combine(ProjectFolder(), ".codex", "config.toml");
        if (!File.Exists(gate)) return;

        var gated = Regex.Matches(File.ReadAllText(gate), "(?m)^\"(.+)\" = \"read\"")
            .Select(match => match.Groups[1].Value).ToArray();
        Compare(Files("*Policies.cs")
            .Where(file => file.StartsWith($"src/{Root}/Modules/", StringComparison.Ordinal))
            .Where(file => !gated.Any(path => file == path || file.StartsWith($"{path}/", StringComparison.Ordinal))),
            "is not in Codex's owner gate, so Codex can change it without asking. "
            + "The owner adds it to .codex/config.toml: \"<path>\" = \"read\".");
    }

    [Fact]
    public void Code_has_no_comments() =>
        Compare(Files("*.cs")
            .Where(file => !file.Contains("/Migrations/"))
            .SelectMany(file => Regex.Matches(Read(file), CommentOrText)
                .Where(match => match.Groups["comment"].Success)
                .Select(match => $"{file}: {match.Value.Split('\n')[0].Trim()}")),
            "is a comment. Delete it, or say it in code: a clearer name, a smaller method, "
            + "or a test that proves the reason.");

    private const string CommentOrText =
        """"(?s)\$*(?<quotes>"{3,}).*?\k<quotes>|\$*@\$?"([^"]|"")*"|\$?"(\\.|[^"\\\n])*"|'(\\.|[^'\\\n])*'""""
        + @"|(?<comment>//[^\r\n]*|/\*.*?\*/)";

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
        var project = ProjectFolder();
        return new[] { "src", "tests" }
            .SelectMany(folder =>
                Directory.EnumerateFiles(Path.Combine(project, folder), pattern, SearchOption.AllDirectories))
            .Concat(Directory.EnumerateFiles(project, pattern))
            .Select(file => Path.GetRelativePath(project, file).Replace('\\', '/'))
            .Where(file => !Regex.IsMatch(file, "/(bin|obj|node_modules)/"))
            .ToArray();
    }

    private static string Read(string file) => File.ReadAllText(Path.Combine(ProjectFolder(), file));

    private static string ProjectFolder()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
            if (Directory.Exists(Path.Combine(folder.FullName, "src", Root))) return folder.FullName;
        throw new DirectoryNotFoundException($"No folder above these tests holds src/{Root}.");
    }

    private static string[] InModules(params string[] folders) =>
        Namespaces($@"^{Regex.Escape(Modules)}\.[^.]+")
            .SelectMany(module => folders.Select(folder => $"{module}.{folder}")).ToArray();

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
