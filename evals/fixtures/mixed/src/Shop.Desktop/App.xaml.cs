using System.IO;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Shop.Desktop.Features.Orders;
using Shop.Desktop.Infrastructure;
using Shop.Desktop.Shell;

namespace Shop.Desktop;

public partial class App : Application
{
    private IHost? host;
    private string dataFolder = "";

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var builder = Host.CreateApplicationBuilder(e.Args);
        dataFolder = builder.Configuration["DataFolder"] ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Shop.Desktop");
        DispatcherUnhandledException += (_, args) => { Report(args.Exception); args.Handled = true; Shutdown(1); };
        AppDomain.CurrentDomain.UnhandledException += (_, args) => Report(args.ExceptionObject as Exception);

        builder.Services.AddSingleton<IOrderFile>(new OrderFile(Path.Combine(dataFolder, "orders.json")));
        builder.Services.AddSingleton<OrdersViewModel>();
        builder.Services.AddSingleton<ShellViewModel>();
        builder.Services.AddSingleton<MainWindow>();
        host = builder.Build();
        host.Start();
        host.Services.GetRequiredService<MainWindow>().Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        // On the thread pool: a hosted service that awaits during stop would wait for the UI thread this call blocks.
#pragma warning disable VSTHRD002 // OnExit cannot be async; the wait runs on the thread pool, so it cannot deadlock the UI thread
        Task.Run(() => host?.StopAsync(TimeSpan.FromSeconds(5))).GetAwaiter().GetResult();
#pragma warning restore VSTHRD002
        host?.Dispose();
        base.OnExit(e);
    }

    private void Report(Exception? exception)
    {
        Directory.CreateDirectory(dataFolder);
        File.AppendAllText(Path.Combine(dataFolder, "errors.log"), $"{DateTimeOffset.UtcNow:O} {exception}{Environment.NewLine}");
    }
}
