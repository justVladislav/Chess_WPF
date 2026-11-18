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
            // Сервис соединения сам поднимает события в потоке UI,
            // поэтому Dispatcher в этих обработчиках не нужен.
            _chessConnection.MoveApplied += async move =>
            {
                if (DataContext is MainWindowViewModel vm)
                    await vm.Board.ApplyServerMoveAsync(move);
            };

            // После обрыва связи могли потеряться ходы, старт или конец партии
            _chessConnection.Reconnected += async () =>
            {
                if (DataContext is MainWindowViewModel vm)
                    await vm.Board.ResyncAsync();
            };

            _chessConnection.GameFinished += gameResult =>
            {
                if (DataContext is MainWindowViewModel vm &&
                    vm.Board.SessionMode == GameSessionMode.Online)
                {
                    vm.ApplyGameResult(gameResult);
                }
            };

            _chessConnection.DrawOffered += ShowOfferDrawView;
            _chessConnection.RematchOffered += ShowRematchOfferView;


            //_chessConnection.RematchOffered += () =>
            //{
            //    _ = Dispatcher.InvokeAsync(() =>
            //    {
            //        ShowRematchOfferView();
            //    });
            //};

            //// После обрыва связи могли потеряться ходы, старт или конец партии
            //_chessConnection.Reconnected += async () =>
            //{
            //    if (DataContext is MainWindowViewModel vm)
            //        await vm.Board.ResyncAsync();
            //};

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

        //// Онлайн: партию начал сервер, номер партии и часы — из его сообщения
        //private void OnSessionReady(GameStartInfo start) =>
        //    StartSession(start.Room.TimeControl!, start.GameNumber, start.Clock);

        //// Локально: сервера нет, поэтому нет ни номера партии, ни снимка часов
        //private void OnSessionReadyLocal(TimeControl time) =>
        //    StartSession(time, gameNumber: null, clock: null);

        //private void StartSession(
        //    TimeControl time,
        //    int? gameNumber,
        //    ClockSnapshot? clock)
        //{
        //    _ = Dispatcher.InvokeAsync(() =>
        //    {
        //        if (_vm is not { } vm)
        //            return;

        //        GameSessionMode mode = gameNumber is null
        //            ? GameSessionMode.Local
        //            : GameSessionMode.Online;

        //        vm.Board.Start(
        //            time.Minutes,
        //            time.IncrementSeconds,
        //            gameNumber,
        //            mode);

        //        // Часы пришли вместе с GameStarted, отдельный запрос не нужен
        //        if (clock is not null)
        //            vm.Board.ApplyClockSnapshot(clock);

        //        vm.ActualSessionState = GameSessionState.Playing;

        //        UnsubscribeSessionEvents();

        //        // Старт любой партии закрывает оба окна, которые могли
        //        // остаться открытыми: настройки (первая партия) и
        //        // результат прошлой партии (реванш).
        //        _settingsView?.Close();
        //        _ = vm.CloseGameResultView();
        //    });
        //}

        private void OnSessionResumed(GameSnapshot snapshot)
        {
            _ = Dispatcher.InvokeAsync(() =>
            {
                if (_vm is not { } vm ||                   
                    snapshot.TimeControl is null)
                    return;

                try
                {
                    // На сервере идёт партия, которой у нас на доске нет
                    if (snapshot.GameNumber != vm.Board.GameNumber)
                    {
                        vm.Board.Start(
                            snapshot.TimeControl.Minutes,
                            snapshot.TimeControl.IncrementSeconds,
                            snapshot.GameNumber,
                            GameSessionMode.Online);

                        // Позиция, история и часы — всё из одного снимка
                        vm.Board.RestoreSnapshot(snapshot);

                        vm.ActualSessionState = GameSessionState.Playing;

                        UnsubscribeSessionEvents();
                        _settingsView?.Close();
                        _ = vm.CloseGameResultView();
                    }

                    // Партия на сервере уже окончена, а мы об этом не знали.
                    // ApplyGameResult сам ничего не делает, если результат уже показан.
                    if (snapshot.Result is not null)
                        vm.ApplyGameResult(snapshot.Result);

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
            _vm.Setup.SessionReadyLocal += OnSessionReadyLocal;
        }

        private void UnsubscribeSessionEvents()
        {
            _vm!.Setup.SessionReady -= OnSessionReady;
            _vm.Setup.SessionResumed -= OnSessionResumed;
            _vm.Setup.SessionReadyLocal -= OnSessionReadyLocal;
        }

        private void SubscribeGameEvents()
        {
            _vm!.ResignRequestedLocal += OnResignRequestedLocal;
            _vm.GameFinished += OnGameFinished;
            _vm.ShowDrawOfferView += ShowOfferDrawView;          
            _vm.Board.SessionOutOfSync += OnSessionResumed;

        }

        private void UnsubscribeGameEvents()
        {
            _vm!.ResignRequestedLocal -= OnResignRequestedLocal;
            _vm.GameFinished -= OnGameFinished;
            _vm.ShowDrawOfferView -= ShowOfferDrawView;           
            _vm.Board.SessionOutOfSync -= OnSessionResumed;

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