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
        private bool _isClosing;
        private readonly ChessConnectionService _chessConnection =
                new("https://localhost:7001/chess");
        private bool _settingsShown;
        private MainWindowViewModel? _vm;
        private SettingsView? _settingsView;
        private bool _initialized;
        public MainWindow()
        {   
            InitializeComponent();
            DataContext = new MainWindowViewModel(_chessConnection);

            // Ходы, переподключение и конец партии обрабатывает ViewModel.
            // В окне остаются только сообщения, которые открывают окна.
            _chessConnection.DrawOffered += ShowOfferDrawView;
            _chessConnection.RematchOffered += ShowRematchOfferView;
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            if (_initialized)
                return;

            if (DataContext is not MainWindowViewModel vm)
                return;

            _initialized = true;
            _vm = vm;


            // Доска спрашивает фигуру для превращения, окно показывает диалог
            _vm.Board.ChoosePromotion = ShowPromotionPieceView;

            _vm.ShowSettingsView += () =>
            {
                ShowSettingsView();
            };

            // Одна подписка на всё время жизни окна. _settingsView обнуляется
            // в OnSettingsViewClosed, поэтому закрытые окна не затрагиваются.
            _vm.CloseSettingsView += () => _settingsView?.Close();

            SubscribeGameEvents();          
            ShowSettingsView();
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

        private void ShowSettingsView()
        {
            if (_vm is not { } vm)
                return;

            if (_settingsView is not null)
                return;

            var settings = new SettingsView
            {
                Owner = this,
                DataContext = vm
            };

            _settingsView = settings;

            vm.ActualSessionState = GameSessionState.Setup;           
            settings.Closed += OnSettingsViewClosed;
            settings.ShowDialog();
        }

        private void OnSettingsViewClosed(object? sender, EventArgs e)
        {
            if (sender is SettingsView settings)
                settings.Closed -= OnSettingsViewClosed;

            _settingsView = null;

            if (_vm?.ActualSessionState == GameSessionState.Setup
                && !_isClosing)
            {   
                Close();
            }
        }

        private void OnResignRequestedLocal()
        {
            _ = Dispatcher.InvokeAsync(() =>
            {
                if (_vm is not { } vm)
                    return;

                var dialog = new WhoResignsView
                {
                    Owner = this
                };

                if (dialog.ShowDialog() == true &&
                    dialog.SelectedColor is PieceColor color)
                {
                    PieceColor winner = color == PieceColor.White
                                        ? PieceColor.Black
                                        : PieceColor.White;

                    vm.ApplyGameResult(new GameResult(winner, GameEndReason.Resignation));
                    
                }
            });
        }

        private void OnGameFinished()
        {
            _ = Dispatcher.InvokeAsync(() =>
            {
                if (_vm is not { } vm)
                    return;

                var window = new GameResultView
                {
                    Owner = this,
                    DataContext = vm.GameResult
                };            

                void CloseResult() => window.Close();

                vm.CloseGameResultRequested += CloseResult;

                window.Exit_Game += () => Close();

                try
                {
                    window.ShowDialog();
                }
                finally
                {
                    vm.CloseGameResultRequested -= CloseResult;
                }
            });
        }

        private void ShowOfferDrawView()
        {
            _ = Dispatcher.InvokeAsync(async () =>
            {
                if (_vm is not { } vm)
                    return;

                var dialog = new ConfirmationDialogView(
                            "DAW OFFER",
                            "Your opponent offers a Draw.\nDo you accept?",
                            "½",
                            "✓ Accept Draw",
                            "No, Continue")
                {
                    Owner = this
                };                

                bool accepted = dialog.ShowDialog() == true;

                if (vm.Board.SessionMode == GameSessionMode.Online)
                {
                    if (accepted)
                        await vm.ApplyDrawAsync();
                    else
                        await vm.DeclineDrawAsync();
                }
                else if (accepted)
                {
                    vm.ApplyGameResult(new GameResult(null, GameEndReason.DrawAgreement));
                }       
            });
        }

        private void ShowRematchOfferView()
        {
            _ = Dispatcher.InvokeAsync(async () =>
            {
                if (_vm is not { } vm)
                    return;

                var dialog = new ConfirmationDialogView(
                            "REMATCH OFFER",
                            "Your opponent offers a Rematch.\nDo you accept?",
                            "♞",
                            "✓ Accept Rematch",
                            "Decline")
                {
                    Owner = this
                };                

                bool accepted = dialog.ShowDialog() == true;

                if (vm.Board.SessionMode == GameSessionMode.Online)
                {
                    if (accepted)
                        await vm.ApplyRematchAsync();
                    else
                        await vm.DeclineRematchAsync();
                }
                else if (accepted)
                {
                    
                }       
            });
        }

        private PieceType? ShowPromotionPieceView(PieceColor color)
        {
            var dialog = new PiecePromotionView(color)
            {
                Owner = this
            };

            return dialog.ShowDialog() == true ? dialog.SelectedPiece : null;
        }

        private void SubscribeGameEvents()
        {
            _vm!.ResignRequestedLocal += OnResignRequestedLocal;
            _vm.GameFinished += OnGameFinished;
            _vm.ShowDrawOfferView += ShowOfferDrawView;           

        }

        private void UnsubscribeGameEvents()
        {
            _vm!.ResignRequestedLocal -= OnResignRequestedLocal;
            _vm.GameFinished -= OnGameFinished;
            _vm.ShowDrawOfferView -= ShowOfferDrawView;           

        }

        private async Task DebugClockAsync(string roomId)
        {
            try
            {
                var clock = await _chessConnection
                    .GetClockSnapshotAsync(roomId);

                if (clock is null)
                    return;

                Debug.WriteLine(
                    $"White: {clock.WhiteMilliseconds} | " +
                    $"Black: {clock.BlackMilliseconds} | " +
                    $"Active: {clock.ActivePlayer}");
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ex.Message);
            }
        }


        private async Task SyncClockAsync(MainWindowViewModel vm)
        {
            if (_chessConnection.CurrentRoomId is not string roomId)
                return;

            try
            {
                var snapshot = await _chessConnection
                    .GetClockSnapshotAsync(roomId);

                if (snapshot is not null)
                {
                    await Dispatcher.InvokeAsync(() =>
                        vm.Board.ApplyClockSnapshot(snapshot));
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Clock sync error: {ex.Message}");
            }
        }
    }
}