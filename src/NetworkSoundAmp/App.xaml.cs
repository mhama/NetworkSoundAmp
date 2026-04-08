using System.Windows;

namespace NetworkSoundAmp;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Handle unhandled exceptions gracefully
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception ex)
            {
                MessageBox.Show(
                    $"Unhandled error: {ex.Message}\n\n{ex.StackTrace}",
                    "NetworkSoundAmp Error",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        };

        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show(
                $"UI Error: {args.Exception.Message}",
                "NetworkSoundAmp Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            args.Handled = true;
        };
    }
}
