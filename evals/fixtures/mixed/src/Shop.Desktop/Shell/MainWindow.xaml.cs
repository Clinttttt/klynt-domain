using System.Windows;

namespace Shop.Desktop.Shell;

internal partial class MainWindow : Window
{
    public MainWindow(ShellViewModel shell)
    {
        InitializeComponent();
        DataContext = shell;
        Loaded += (_, _) => shell.Orders.LoadCommand.Execute(null);
    }
}
