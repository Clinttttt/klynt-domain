# WPF

Desktop rules for WPF apps. Layout, startup and tests: [Desktop](../../architecture/desktop/wpf.md). General .NET rules: [.NET](../backend/dotnet.md).

- Keep the UI thread free: `await` I/O. Change `ObservableCollection`s and UI elements on the UI thread; background work hands its results to view models as [Desktop](../../architecture/desktop/wpf.md) describes. WPF marshals scalar `INotifyPropertyChanged` updates itself.
- `async void` only in event handlers, wrapped in `try`/`catch`.
- MVVM (the project's toolkit, or CommunityToolkit.Mvvm in a new app) once a view has real state; code-behind is fine for pure view concerns.
- Unsubscribe events and dispose timers when a window closes; test opening and closing it repeatedly.
- Check DPI scaling, keyboard navigation and multiple monitors; test install, upgrade and uninstall on a clean machine.
