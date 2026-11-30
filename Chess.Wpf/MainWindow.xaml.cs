using Chess.Wpf.Services;
using Chess.Wpf.ViewModels;
using Chess.Wpf.Views;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;


namespace Chess.Wpf
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
        private readonly ChessConnectionService _chessConnection;
        private bool _initialized;
        private bool _isClosing;

        public MainWindow(ChessConnectionService connection)
        {
            InitializeComponent();
            _chessConnection = connection;
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            if (_initialized)
                return;

            _initialized = true;

            if (DataContext is MainWindowViewModel vm)
                vm.ShowSettings();
        }

        // Сколько ждать отключения от сервера, прежде чем всё равно закрыться
        private static readonly TimeSpan DisconnectTimeout = TimeSpan.FromSeconds(2);

        private bool _disconnected;

        // Окно не закрывается, пока не уйдёт отключение (D6): иначе процесс
        // мог завершиться раньше, и сервер узнал бы об уходе только по таймауту.
        // Первый Closing отменяем, отключаемся и закрываем окно ещё раз.
        private async void Window_Closing(
            object sender, CancelEventArgs e)
        {
            if (_disconnected)
                return;                         // второй заход — закрываемся по-настоящему

            e.Cancel = true;

            if (_isClosing)
                return;                         // отключение уже идёт

            _isClosing = true;

            try
            {
                await _chessConnection.DisconnectAsync().WaitAsync(DisconnectTimeout);
            }
            catch (Exception ex)
            {
                ClientLog.Error(ex, "Disconnect on close");
            }

            _disconnected = true;

            // Без соединения DisconnectAsync уже завершён, и мы всё ещё внутри
            // Closing, где Close() запрещён. Закрываем после выхода из обработчика.
            _ = Dispatcher.InvokeAsync(Close);
        }

    }
}