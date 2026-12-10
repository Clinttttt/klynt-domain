using System.Reflection;
using System.Text.RegularExpressions;
using NetArchTest.Rules;
using Xunit;

namespace Project.Api.Tests.Architecture;

// Architecture tests: the build goes red when code lands in the wrong place.
// Needs the NetArchTest.Rules package. Copy into the test project, set Root, delete rules your layout does not use.
// Existing project: run once, then pass today's offenders to Check as a baseline, e.g.
//   Check(rule, "Project.Api.Controllers.LegacyOrdersController");
// New offenders fail; a baselined offender that gets fixed fails until you delete it from the list.
public sealed class StructureTests
{
    private static readonly Assembly App = typeof(Program).Assembly;
    private const string Root = "Project.Api";
    private const string Modules = $"{Root}.Modules"; // {Root}.Modules.{Module}.Domain, .Data and .Features.{UseCase}

    [Fact] // Endpoints and controllers translate HTTP only; data access and rules belong in the handler.
    public void Http_edge_does_not_use_persistence() =>
        Check(Types.InAssembly(App)
            .That().HaveNameEndingWith("Endpoint").Or().HaveNameEndingWith("Controller")
            .ShouldNot().HaveDependencyOnAny("Microsoft.EntityFrameworkCore", $"{Root}.Infrastructure.Persistence"));

    [Fact] // Business rules stay free of the web, the database and the other layers.
    public void Domain_depends_on_nothing_outside_it() =>
        Check(Types.InAssembly(App)
            .That().ResideInNamespaceMatching($@"^{Regex.Escape(Root)}\.(Modules\.[^.]+\.)?Domain(\.|$)")
            .ShouldNot().HaveDependencyOnAny(["Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore",
                "System.ComponentModel.DataAnnotations.Schema", $"{Root}.Infrastructure", .. InModules("Data"), .. InModules("Features")]));

    [Fact] // Shared infrastructure may map a module's entities, but never runs its use cases.
    public void Infrastructure_does_not_depend_on_features() =>
        Check(Types.InAssembly(App)
            .That().ResideInNamespace($"{Root}.Infrastructure")
            .ShouldNot().HaveDependencyOnAny(InModules("Features")));

    [Fact] // Handlers take plain values and return results: the user comes from CurrentUser, the HTTP response from the endpoint.
    public void Handlers_do_not_use_http_types() =>
        Check(Types.InAssembly(App)
            // Handlers that implement a shared interface: select by it instead, so a handler with another name is still checked:
            // .That().ImplementInterface(typeof(ICommandHandler<>))
            .That().ResideInNamespaceMatching($@"^{Regex.Escape(Modules)}\.[^.]+\.Features\.").And().HaveNameEndingWith("Handler")
            .ShouldNot().HaveDependencyOnAny("Microsoft.AspNetCore.Http", "Microsoft.AspNetCore.Mvc", "System.Security.Claims"));

    [Fact] // A use case never reaches into another one, in its own module or elsewhere. Shared code sits at the module's root.
    public void Use_cases_do_not_depend_on_each_other()
    {
        var useCases = Namespaces($@"^{Regex.Escape(Modules)}\.[^.]+\.Features\.[^.]+");
        Assert.NotEmpty(useCases);

        Compare(useCases.SelectMany(useCase => Types.InAssembly(App)
            .That().ResideInNamespaceMatching($@"^{Regex.Escape(useCase)}(\.|$)")
            .ShouldNot().HaveDependencyOnAny(useCases.Where(other => other != useCase).ToArray())
            .GetResult().FailingTypeNames ?? []));
    }

    private static string[] InModules(string part) =>
        Namespaces($@"^{Regex.Escape(Modules)}\.[^.]+").Select(module => $"{module}.{part}").ToArray();

    private static string[] Namespaces(string pattern) => App.GetTypes()
        .Select(type => Regex.Match(type.Namespace ?? "", pattern))
        .Where(match => match.Success).Select(match => match.Value).Distinct().ToArray();

    private static void Check(ConditionList rule, params string[] baseline) =>
        Compare(rule.GetResult().FailingTypeNames ?? [], baseline);

    private static void Compare(IEnumerable<string> failing, params string[] baseline)
    {
        var offenders = failing.Distinct().ToList();
        var added = offenders.Except(baseline).ToList();
        var fixedOnes = baseline.Except(offenders).ToList();
        Assert.True(added.Count == 0, "Wrong place: " + string.Join(", ", added));
        Assert.True(fixedOnes.Count == 0, "Fixed, remove from the baseline: " + string.Join(", ", fixedOnes));
    }
}
