using System.Windows;
using System.Windows.Threading;

namespace MopDisk.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnUnhandledException;
    }

    private static void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show($"Une erreur inattendue est survenue :\n\n{e.Exception.Message}",
            "MopDisk", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
