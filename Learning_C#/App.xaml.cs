using Learning_C_.Services;
using Learning_C_.ViewModels;
using Learning_C_.Views;
using System.Windows;

namespace Learning_C_
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            // Последняя линия обороны (D1): ошибка, которую никто не поймал,
            // попадает в журнал, а не закрывает приложение молча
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

            // Ошибка не в потоке UI: процесс уже не спасти, но причина останется в журнале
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

            // Старые файлы сессий: их комнаты давно удалены сервером (D5)
            try
            {
                RoomSessionStore.DeleteStale();
            }
            catch (Exception ex)
            {
                ClientLog.Error(ex, "Delete stale sessions");
            }

            // Здесь собирается всё приложение
            var connection = new ChessConnectionService(settings.ServerUrl);
            var window = new MainWindow(connection);
            window.DataContext = new MainWindowViewModel(
                connection, new WpfDialogService(window));

            MainWindow = window;
            window.Show();
        }
    }
}