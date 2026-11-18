using Chess.Core.AppConstants;
using Chess.Core.Models;
using Learning_C_.Services;
using Learning_C_.ViewModels;
using Learning_C_.Views;
using Learning_C_.Views.Dialogs;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;


namespace Learning_C_
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : Window
    {
       
        private readonly ChessConnectionService _chessConnection =
                new("https://localhost:7001/chess");       
        private MainWindowViewModel? _vm;
        private bool _initialized;
        private bool _isClosing;
        public MainWindow()
        {   
            InitializeComponent();
            // Здесь собирается всё приложение: соединение, окна, ViewModel
            _vm = new MainWindowViewModel(_chessConnection, new WpfDialogService(this));
            DataContext = _vm;

        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            if (_initialized)
                return;


            _initialized = true;
            _vm!.ShowSettings();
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