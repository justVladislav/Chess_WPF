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