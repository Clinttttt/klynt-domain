using System.IO;   // WPF projects leave it out of the implicit usings
using System.Reflection;
using System.Text.RegularExpressions;
using NetArchTest.Rules;
using Xunit;

namespace Project.App.Tests.Architecture;

// Desktop architecture tests (Klynt's docs/architecture/desktop/wpf.md): the build goes red when WPF code lands in the wrong place.
// Needs NetArchTest.Rules. The test project targets net10.0-windows with UseWPF and references the app and {App}.Core.
// Copy into the test project and set Root. No {App}.Core project: delete Core and the two tests that use it.
// Each message says what is wrong and where the code belongs; the agent reads it when a test fails.
// Existing project: pass today's offenders to Check after the message as a baseline (see ArchitectureTests.example.cs).
public sealed class DesktopStructureTests
{
    private static readonly Assembly App = typeof(Project.App.App).Assembly;
    private static readonly Assembly Core = typeof(Project.Core.AnyType).Assembly;   // replace AnyType with any public type in {App}.Core
    private const string Root = "Project.App";
    private const string Features = $"{Root}.Features";   // {Root}.Features.{Screen}

    [Fact]
    public void View_models_use_no_windows_or_platform_services() =>
        Check(Types.InAssembly(App).That().HaveNameEndingWith("ViewModel")
            // Names match as prefixes: System.Windows.Window also catches WindowState, which belongs in the view.
            .ShouldNot().HaveDependencyOnAny("System.Windows.Controls", "System.Windows.Window", "System.Windows.MessageBox",
                "System.Windows.Threading.Dispatcher", "System.Windows.Application", "Microsoft.Web.WebView2",
                "System.Diagnostics.Process", "Microsoft.Win32"),
            "uses a window, control, dispatcher or platform service, so no test can create it. Ask an interface from Infrastructure instead: "
            + "Dialogs for MessageBox and file pickers, a launcher for Process, the page bridge for WebView2, a settings store for the registry.");

    [Fact]
    public void Features_do_not_use_each_other()
    {
        var features = Namespaces($@"^{Regex.Escape(Features)}\.[^.]+");
        Assert.NotEmpty(features);

        Compare(features.SelectMany(feature => Types.InAssembly(App)
            .That().ResideInNamespaceMatching($@"^{Regex.Escape(feature)}(\.|$)")
            .ShouldNot().HaveDependencyOnAny(features.Where(other => other != feature).ToArray())
            .GetResult().FailingTypeNames ?? []),
            "uses another feature. Features talk through the shell: ShellViewModel owns both and connects them. "
            + "A type two features need moves to Controls/, Converters/ or Infrastructure/.");
    }

    [Fact]
    public void Infrastructure_does_not_use_features_or_the_shell() =>
        Check(Types.InAssembly(App).That().ResideInNamespace($"{Root}.Infrastructure")
            .ShouldNot().HaveDependencyOnAny(Features, $"{Root}.Shell"),
            "uses a feature or the shell. Infrastructure serves them through interfaces and never calls back: return a value or raise an event the view model handles.");

    // Core's namespaces, from its types: its assembly name may differ from them (Prism.Core holds Prism.Build).
    // Names match as prefixes, so a Core namespace that also starts the app's ("Prism" for Prism.App) is listed type by type.
    private static readonly string[] CoreNames = [.. Core.GetTypes()
        .Where(type => type.Namespace is not null && !type.IsNested && !type.Name.StartsWith('<'))
        .Select(type => $"{Root}.".StartsWith($"{type.Namespace}.", StringComparison.Ordinal) ? type.FullName! : type.Namespace!)
        .Distinct()];

    [Fact]
    public void Views_do_not_use_core()
    {
        Assert.NotEmpty(CoreNames);   // an empty list would pass while checking nothing
        Check(Types.InAssembly(App).That().HaveNameEndingWith("View").Or().HaveNameEndingWith("Window")
            .ShouldNot().HaveDependencyOnAny(CoreNames),
            "uses the Core library from code-behind. A view binds to its view model; move the call into the view model or an Infrastructure service.");
    }

    [Fact]
    public void Core_references_no_wpf_or_webview2() =>
        Compare(Core.GetReferencedAssemblies().Select(reference => reference.Name ?? "")
            .Where(name => name is "PresentationFramework" or "PresentationCore" or "WindowsBase" or "System.Xaml" || name.StartsWith("Microsoft.Web.WebView2")),
            "is referenced by the Core library, which a second host (a CLI, a service) also loads. Keep UI types in the app; Core takes and returns plain values.");

    // A check switched off where the code is written leaves no trace in the build. Reads all of src/ and tests/: with an API in the repository too, keep it in one test project.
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
