# Desktop (WPF)

One person works in a Windows desktop app. Choosing this shape: [Architecture](../system-design.md), Problem shapes. Behaviour rules (UI thread, `async void`, closing windows, DPI): [WPF](../../stacks/desktop/wpf.md). WinUI 3, Avalonia and WinForms are not covered yet.

## Default shape

One WPF project and one test project. There is no desktop starter yet: create them with `dotnet new wpf` and `dotnet new xunit`, and use the starter's build settings: its `Directory.Build.props` without the `BannedSymbols.txt` and `CodeMetricsConfig.txt` items, and central package versions in `Directory.Packages.props`.

```text
src/{App}/                      WPF, net11.0-windows
├── App.xaml(.cs)               builds the host, global exception handler; App.xaml only merges Themes/
├── app.manifest, the icon
├── Shell/                      MainWindow.xaml(.cs), ShellViewModel.cs
├── Features/<Screen>/          <Screen>View.xaml(.cs), <Screen>ViewModel.cs, the screen's own item types
├── Infrastructure/             dialogs, process launch, settings file, file watchers, web view bridge
├── Themes/                     resource dictionaries: styles, brushes
└── Controls/, Converters/      only what two or more features use
src/{App}.Core/                 only when a second host exists (Add only when); a folder per capability: Library/, Build/
tests/{App}.Tests/              net11.0-windows with UseWPF; references the app
```

- **A screen is a feature**, and so is each panel with its own state: a list beside a detail pane is two features in one window. Its view, view model and the types only it uses sit together in `Features/<Screen>/`. A converter or control one feature uses stays in that feature.
- **View models** are `internal sealed partial` classes on CommunityToolkit.Mvvm (`[ObservableProperty]`, `[RelayCommand]`). Each holds one screen's state and commands. A window whose constructor takes one is internal too: `x:ClassModifier="internal"` in its XAML and `internal partial class` in its code-behind. It reaches windows and the operating system only through Infrastructure interfaces it takes in its constructor, so a test creates it with fakes.
- **Code-behind** holds view-only work, such as focus, drag-and-drop gestures and animation, and calls the view model for the rest.
- **The shell connects features.** `ShellViewModel` owns the features' view models and wires them together, for example a selection in one opens in another. The toolkit's messenger is for windows the shell does not own.
- **Infrastructure** is all operating-system and platform work, plus small helpers the other folders share (task extensions). `Dialogs` (message box, file and folder pickers) comes first. Each class a view model uses has an interface beside it. A record that features and Infrastructure share, such as `Note`, sits beside the store that saves it; it moves to `{App}.Core` once Core exists.
- **Background work reaches the UI thread through an `await`.** Watchers and other background work live in Infrastructure and hand their results over a `Channel`. The view model reads it in a loop it starts on the UI thread (`await foreach (var change in watcher.Changes.ReadAllAsync())`), so each step resumes there and may change `ObservableCollection`s. Where an event fits better, Infrastructure raises it on the UI thread with `Dispatcher.InvokeAsync`. Either way a view-model test needs no dispatcher.
- **A control that needs setup code**, such as WebView2, stays in the view, which hands it to an Infrastructure bridge at load. The bridge owns its settings, navigation rules and message protocol; the view model talks to the bridge's interface.
- **Namespaces follow folders.** In `.editorconfig`, set `dotnet_style_namespace_match_folder = true` and `dotnet_diagnostic.IDE0130.severity = warning`. With the build settings above, a file whose namespace differs from its folder fails `dotnet build` (checked with the .NET 10 SDK).
- **Data folder.** The app reads it from configuration (`DataFolder`, default `%LOCALAPPDATA%\{App}`) and writes `errors.log` there. The smoke test points it at an empty folder.
- **Packages:** CommunityToolkit.Mvvm, Microsoft.Extensions.Hosting; in tests, NetArchTest.Rules and Microsoft.Extensions.TimeProvider.Testing. Other MVVM frameworks are a decision for the owner.

## Startup

Remove `StartupUri` from `App.xaml`. The .NET Generic Host creates the windows and view models, and gives logging and configuration:

```csharp
protected override void OnStartup(StartupEventArgs e)
{
    base.OnStartup(e);
    var builder = Host.CreateApplicationBuilder(e.Args);
    dataFolder = builder.Configuration["DataFolder"] ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "{App}");
    DispatcherUnhandledException += (_, args) => { Report(args.Exception); args.Handled = true; Shutdown(1); };
    AppDomain.CurrentDomain.UnhandledException += (_, args) => Report(args.ExceptionObject as Exception);

    builder.Services.AddSingleton<IDialogs, Dialogs>();
    builder.Services.AddSingleton<LibraryViewModel>();
    builder.Services.AddSingleton<ShellViewModel>();
    builder.Services.AddSingleton<MainWindow>();
    builder.Services.AddHostedService<FolderWatcher>();
    host = builder.Build();
    host.Start();
    host.Services.GetRequiredService<MainWindow>().Show();
}

protected override void OnExit(ExitEventArgs e)
{
    Task.Run(() => host?.StopAsync(TimeSpan.FromSeconds(5))).GetAwaiter().GetResult();
    host?.Dispose();
    base.OnExit(e);
}
```

`Report` appends the exception to `errors.log` in the data folder. `OnExit` stops the host on the thread pool: a hosted service that awaits during stop would otherwise wait for the UI thread this call blocks, and the app would hang on close.

## Verify

- **View-model tests** (xUnit) carry the behaviour: create the view model with fake Infrastructure interfaces, run a command, assert its state. Use `FakeTimeProvider` for debounce, timers and "out of date". Add `<InternalsVisibleTo Include="{App}.Tests" />` to the app project.
- **Core tests**, when Core exists: plain xUnit.
- **Tests mirror `src/`:** `tests/{App}.Tests/App/Features/<Screen>/` for the app and `Core/<Capability>/` for Core; without Core, `Features/<Screen>/` at the top.
- **Architecture tests**: copy `templates/dotnet/DesktopArchitectureTests.example.cs`, set `Root` and replace `AnyType` with any public type of `{App}.Core`. Without a Core project, delete `Core` and the two tests that use it. `dotnet new wpf` writes comments, which the build refuses: delete them.
- **UI smoke test**: copy `templates/dotnet/DesktopSmokeTest.example.cs` and set `ExeName`. It starts the exe three times, finds the main window through UI Automation (built into Windows desktop .NET), closes it, and checks exit code 0 and no `errors.log`. It catches startup crashes, missing resources and a hang on close. Every other test that starts the app joins its `Desktop UI` collection, which runs alone: two tests reaching UI Automation at once fail intermittently.

| Check | Enforced by |
| --- | --- |
| View models use no window, control, `MessageBox`, `Dispatcher`, `Application.Current`, WebView2, `Process` or `Microsoft.Win32` | architecture test |
| A feature does not reference another feature | architecture test |
| Infrastructure does not reference `Features` or `Shell` | architecture test |
| Views and windows do not reference `{App}.Core` | architecture test |
| `{App}.Core` references no WPF or WebView2 assembly | architecture test |
| The app starts, shows its main window and closes cleanly | UI smoke test |
| Namespaces follow folders | IDE0130 in the build |
| The C# has no comments ([Enforcement](../../verification/checks.md)) | the build |
| No code switches a check off | architecture test |

## Add only when

| Add | When |
| --- | --- |
| `Infrastructure/Navigator` (with an interface) | there is a second screen to navigate to |
| `src/{App}.Core` (no WPF) | a second host, such as a CLI or a service, reuses the non-UI code |
| the toolkit's messenger | windows the shell does not own need to talk |
| `Controls/`, `Converters/` | a second feature uses the type |

## Record it

The plan names this shape in the project's first ADR ([template](../../../templates/docs/adr.md)), with any "Add only when" row already applied and why.
