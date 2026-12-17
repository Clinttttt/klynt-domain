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
    public void Migrations_only_add() =>
        Compare(App.GetTypes()
            .Where(type => type.IsSubclassOf(typeof(Migration)) && !type.IsAbstract)
            .Where(type => ((Migration)Activator.CreateInstance(type)!).UpOperations.Any(Breaks))
            .Select(type => type.GetCustomAttribute<MigrationAttribute>()?.Id ?? type.Name),
            "drops, renames or narrows a column or table in Up(), adds a required column without a default, or runs SQL this test cannot read. "
            + "The previous version still uses the old shape during the deploy and after a rollback. Expand and contract instead: add the new shape, move to it, "
            + "and drop the old one only after a release that no longer uses it (Klynt's docs/stacks/postgresql.md). "
            + "Once no deployed version uses the old shape, the owner adds the migration's id to this list.");

    private static bool Breaks(MigrationOperation operation) => operation switch
    {
        DropColumnOperation or DropTableOperation or RenameColumnOperation or RenameTableOperation or SqlOperation => true,
        AddColumnOperation add => !add.IsNullable && add.DefaultValue is null && add.DefaultValueSql is null && add.ComputedColumnSql is null,
        AlterColumnOperation alter => alter.ClrType != alter.OldColumn.ClrType || alter.ColumnType != alter.OldColumn.ColumnType
            || (alter.OldColumn.IsNullable && !alter.IsNullable) || (alter.MaxLength ?? int.MaxValue) < (alter.OldColumn.MaxLength ?? int.MaxValue),
        _ => false,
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
