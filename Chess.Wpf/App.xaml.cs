using Chess.Wpf.Services;
using Chess.Wpf.ViewModels;
using Chess.Wpf.Views;
using System.Windows;

namespace Chess.Wpf
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            // Last line of defence: an error nobody caught goes to the log
            // instead of silently closing the app
            DispatcherUnhandledException += (_, args) =>
            {
                ClientLog.Error(args.Exception, "UI thread");
                MessageBox.Show(
                    $"Something went wrong:\n{args.Exception.Message}\n\nDetails: {ClientLog.FilePath}",
                    "Chess", MessageBoxButton.OK, MessageBoxImage.Error);
                args.Handled = true;
            };

            TaskScheduler.UnobservedTaskException += (_, args) =>
            {
                ClientLog.Error(args.Exception, "Unobserved task");
                args.SetObserved();
            };

            // An error off the UI thread: the process cannot be saved, but the cause stays in the log
            AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            {
                if (args.ExceptionObject is Exception ex)
                    ClientLog.Error(ex, "Background thread");
            };

            ClientSettings settings;
            try
            {
                settings = ClientSettings.Load(e.Args);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Settings error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                Shutdown(1);
                return;
            }

            // Old session files: their rooms were deleted by the server long ago
            try
            {
                RoomSessionStore.DeleteStale();
            }
            catch (Exception ex)
            {
                ClientLog.Error(ex, "Delete stale sessions");
            }

            // Compose the application
            var connection = new ChessConnectionService(settings.ServerUrl);
            var window = new MainWindow(connection);
            window.DataContext = new MainWindowViewModel(
                connection, new WpfDialogService(window));

            MainWindow = window;
            window.Show();
        }
    }
}