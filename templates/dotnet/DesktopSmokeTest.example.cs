using System.Diagnostics;
using System.IO;   // WPF projects leave System.IO out of the implicit usings
using System.Windows.Automation;
using Xunit;

namespace Project.App.Tests;

// UI smoke test (Klynt's docs/architecture/desktop/wpf.md): the app starts, shows its main window and closes cleanly, three times.
// UI Automation ships with Windows desktop .NET: the test project targets net10.0-windows with UseWPF and needs no package.
// The app reads its data folder from configuration ("DataFolder") and writes errors.log there, so each run uses an empty
// temp folder and the person's files stay untouched. Copy into the test project and set ExeName.
// Every test that starts the app joins the "Desktop UI" collection: two tests reaching UI Automation at once in one run
// can fail with a COMException from AutomationElement.RootElement.
[CollectionDefinition(DesktopUi.Name, DisableParallelization = true)]
public sealed class DesktopUi { public const string Name = "Desktop UI"; }

[Collection(DesktopUi.Name)]
public sealed class DesktopSmokeTest
{
    private const string ExeName = "Project.App";
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(30);

    [Fact]
    public void Starts_shows_the_main_window_and_closes_cleanly()
    {
        var data = Directory.CreateTempSubdirectory("smoke-").FullName;
        var crashLog = Path.Combine(data, "errors.log");
        try
        {
            for (var run = 1; run <= 3; run++)
            {
                var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, ExeName + ".exe")) { UseShellExecute = false };
                start.Environment["DataFolder"] = data;
                using var app = Process.Start(start)!;
                try
                {
                    var window = MainWindow(app);
                    Assert.True(window is not null, $"run {run}: no main window. {Outcome(app, crashLog)}");
                    ((WindowPattern)window.GetCurrentPattern(WindowPattern.Pattern)).Close();
                    Assert.True(app.WaitForExit(Wait), $"run {run}: still running {Wait.TotalSeconds} s after its window closed; "
                        + "a foreground thread, timer or hosted service keeps it alive.");
                    Assert.True(app.ExitCode == 0 && !File.Exists(crashLog), $"run {run}: did not close cleanly. {Outcome(app, crashLog)}");
                }
                finally
                {
                    if (!app.HasExited) app.Kill(entireProcessTree: true);
                }
            }
        }
        finally
        {
            Directory.Delete(data, recursive: true);
        }
    }

    private static AutomationElement? MainWindow(Process app)
    {
        var condition = new PropertyCondition(AutomationElement.ProcessIdProperty, app.Id);
        for (var watch = Stopwatch.StartNew(); watch.Elapsed < Wait && !app.HasExited; Thread.Sleep(200))
            if (AutomationElement.RootElement.FindFirst(TreeScope.Children, condition) is { } window) return window;
        return null;
    }

    private static string Outcome(Process app, string crashLog) =>
        (app.HasExited ? $"Exit code {app.ExitCode}." : $"Still starting after {Wait.TotalSeconds} s.")
        + (File.Exists(crashLog) ? " errors.log: " + File.ReadAllText(crashLog) : " No errors.log.");
}
