using System.Windows;
using System.Windows.Threading;

namespace DropTune;

public partial class App : Application
{
    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(e.Exception.Message, "DropTune", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
