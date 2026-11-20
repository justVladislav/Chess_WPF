using Learning_C_.Services;
using Learning_C_.ViewModels;
using Learning_C_.Views;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;


namespace Learning_C_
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

        private async void Window_Closing(
            object sender, CancelEventArgs e)
        {
            if (_isClosing)
                return;

            _isClosing = true;

            try
            {
                await _chessConnection.DisconnectAsync();
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Disconnect error: {ex.Message}");
            }
        }

    }
}