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

        // How long to wait for the disconnect before closing anyway
        private static readonly TimeSpan DisconnectTimeout = TimeSpan.FromSeconds(2);

        private bool _disconnected;

        // The window does not close until the disconnect is sent: otherwise the process
        // could exit first, and the server would notice only by timeout.
        // Cancel the first Closing, disconnect, then close the window again.
        private async void Window_Closing(
            object sender, CancelEventArgs e)
        {
            if (_disconnected)
                return;                         // second pass: close for real

            e.Cancel = true;

            if (_isClosing)
                return;                         // disconnect already in progress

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

            // Without a connection DisconnectAsync has already completed and we are still
            // inside Closing, where Close() is not allowed. Close after the handler returns.
            _ = Dispatcher.InvokeAsync(Close);
        }

    }
}