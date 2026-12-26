using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using NetArchTest.Rules;
using Xunit;

namespace Project.App.Tests.Architecture;

public sealed class DesktopStructureTests
{
    private static readonly Assembly App = typeof(Project.App.App).Assembly;
    private static readonly Assembly Core = typeof(Project.Core.AnyType).Assembly;
    private const string Root = "Project.App";
    private const string Features = $"{Root}.Features";

    [Fact]
    public void View_models_use_no_windows_or_platform_services() =>
        Check(Types.InAssembly(App).That().HaveNameEndingWith("ViewModel")
            .ShouldNot().HaveDependencyOnAny(
                "System.Windows.Controls", "System.Windows.Window", "System.Windows.MessageBox",
                "System.Windows.Threading.Dispatcher", "System.Windows.Application", "Microsoft.Web.WebView2",
                "System.Diagnostics.Process", "Microsoft.Win32"),
            "uses a window, control, dispatcher or platform service, so no test can create it. "
            + "Ask an interface from Infrastructure instead: Dialogs for MessageBox and file pickers, "
            + "a launcher for Process, the page bridge for WebView2, a settings store for the registry.");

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
            "uses a feature or the shell. Infrastructure serves them through interfaces and never calls back: "
            + "return a value or raise an event the view model handles.");

    private static readonly string[] CoreNames = [.. Core.GetTypes()
        .Where(type => type.Namespace is not null && !type.IsNested && !type.Name.StartsWith('<'))
        .Select(type => NamespaceAlsoStartsTheAppsName(type) ? type.FullName! : type.Namespace!)
        .Distinct()];

    private static bool NamespaceAlsoStartsTheAppsName(Type type) =>
        $"{Root}.".StartsWith($"{type.Namespace}.", StringComparison.Ordinal);

    [Fact]
    public void Views_do_not_use_core()
    {
        Assert.NotEmpty(CoreNames);
        Check(Types.InAssembly(App).That().HaveNameEndingWith("View").Or().HaveNameEndingWith("Window")
            .ShouldNot().HaveDependencyOnAny(CoreNames),
            "uses the Core library from code-behind. A view binds to its view model; "
            + "move the call into the view model or an Infrastructure service.");
    }

    [Fact]
    public void Core_references_no_wpf_or_webview2() =>
        Compare(Core.GetReferencedAssemblies().Select(reference => reference.Name ?? "")
            .Where(name => name is "PresentationFramework" or "PresentationCore" or "WindowsBase" or "System.Xaml"
                || name.StartsWith("Microsoft.Web.WebView2")),
            "is referenced by the Core library, which a second host (a CLI, a service) also loads. "
            + "Keep UI types in the app; Core takes and returns plain values.");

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
