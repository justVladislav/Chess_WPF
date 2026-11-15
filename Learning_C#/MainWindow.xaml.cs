using Chess.Core.AppConstants;
using Chess.Core.Models;
using Learning_C_.Services;
using Learning_C_.ViewModels;
using Learning_C_.Views;
using Learning_C_.Views.Dialogs;
using System.ComponentModel;
using System.Data.Common;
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

            _chessConnection.MoveAccepted += (from, to) =>
            {
                _ = Dispatcher.InvokeAsync(() =>
                {
                    //Debug.WriteLine(
                    //    $"DataContext: {DataContext?.GetType().Name ?? "NULL"}");

                    if (DataContext is MainWindowViewModel vm)                    
                    {
                      
                        vm.Board.ApplyServerMove(from, to);
                    }
                });
            };

            _chessConnection.ClockUpdated += snapshot =>
            {
                _ = Dispatcher.InvokeAsync(() =>
                {
                    if (DataContext is MainWindowViewModel vm &&
                        vm.Board.SessionMode == GameSessionMode.Online)
                    {
                        vm.Board.ApplyClockSnapshot(snapshot);
                    }
                });
            };

            _chessConnection.GameFinished += gameResult =>
            {
                _ = Dispatcher.InvokeAsync(() =>
                {
                    if (DataContext is MainWindowViewModel vm &&
                        vm.Board.SessionMode == GameSessionMode.Online)
                    {
                        vm.ApplyGameResult(gameResult);
                        
                    }
                });
            };

            _chessConnection.DrawOffered += () =>
            {
                _ = Dispatcher.InvokeAsync(() =>
                {
                    ShowOfferDrawView();
                });
            };

            _chessConnection.RematchOffered += () =>
            {
                _ = Dispatcher.InvokeAsync(() =>
                {
                    ShowRematchOfferView();
                });
            };
        }

        private void Window_Loaded(object sender, RoutedEventArgs e)
        {
            if (_initialized)
                return;

            if (DataContext is not MainWindowViewModel vm)
                return;

            _initialized = true;
            _vm = vm;


            _vm.ShowSettingsView += () =>
            {
                ShowSettingsView();
            };

            SubscribeGameEvents();
            SubscribeSessionEvents();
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

        //private void OnGameResultViewClosed(object? sender, EventArgs e)
        //{
        //    if (sender is GameResultView gameResultView)
        //        gameResultView.Closed -= OnGameResultViewClosed;
        //}

        private void OnSessionReady(GameSessionMode mode, TimeControl tc)
        {
            _ = Dispatcher.InvokeAsync(() =>
            {
                if (_vm is not { } vm)
                    return;

                vm.Board.Start(
                    tc.Minutes,
                    tc.IncrementSeconds,
                    mode);

                vm.ActualSessionState = GameSessionState.Playing;

                if (mode == GameSessionMode.Online)
                    _ = SyncClockAsync(vm);

                UnsubscribeSessionEvents();

                // Старт любой партии закрывает оба окна, которые могли
                // остаться открытыми: настройки (первая партия) и
                // результат прошлой партии (реванш).
                _settingsView?.Close();
                _ = vm.CloseGameResultView();
            });
        }

        private void OnSessionResumed(GameSnapshot snapshot)
        {
            _ = Dispatcher.InvokeAsync(() =>
            {
                if (_vm is not { } vm ||
                    vm.ActualSessionState == GameSessionState.Playing ||
                    snapshot.TimeControl is null)
                    return;

                try
                {
                    vm.Board.Start(
                        snapshot.TimeControl.Minutes,
                        snapshot.TimeControl.IncrementSeconds,
                        GameSessionMode.Online);

                    vm.Board.RestoreSnapshot(snapshot);

                    vm.ActualSessionState = GameSessionState.Playing;

                    _ = SyncClockAsync(vm);

                    UnsubscribeSessionEvents();
                    _settingsView?.Close();
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Restore failed: {ex.Message}");
                }
            });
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

                SubscribeSessionEvents();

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

        private void SubscribeSessionEvents()
        {
            _vm!.Setup.SessionReady += OnSessionReady;
            _vm.Setup.SessionResumed += OnSessionResumed;
        }

        private void UnsubscribeSessionEvents()
        {
            _vm!.Setup.SessionReady -= OnSessionReady;
            _vm.Setup.SessionResumed -= OnSessionResumed;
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
    }
}