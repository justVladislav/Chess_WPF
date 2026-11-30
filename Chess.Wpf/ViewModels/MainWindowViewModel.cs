
using Chess.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel; 
using CommunityToolkit.Mvvm.Input;
using Chess.Wpf.Services;
using System.Diagnostics;


namespace Chess.Wpf.ViewModels
{

    public partial class MainWindowViewModel : ObservableObject
    {
        private readonly IDialogService _dialogs;
        public GameSetupViewModel Setup { get; }
        public ChessBoardViewModel Board { get; }
        public ChatViewModel Chat { get; }

        [ObservableProperty]
        private GameResultViewModel _gameResult;

        [ObservableProperty]
        private GameSessionState? _actualSessionState;
        private ChessConnectionService _connection;

        [ObservableProperty]
        private GameSettings? _currentGameSettings;

        public MainWindowViewModel(ChessConnectionService connection, IDialogService dialogs)
        {
            _dialogs = dialogs;
            Setup = new GameSetupViewModel(connection);
            Board = new ChessBoardViewModel(connection, dialogs);
            Chat = new ChatViewModel(connection, Setup);

            GameResult = new GameResultViewModel();
            _connection = connection;

            // Async handlers run through Run: an exception inside goes
            // to the log and the status line instead of crashing the app
            Board.ResignRequested += () => Run(OnResignRequested, "Resign");
            Board.DrawRequested += () => Run(OnDrawRequested, "Draw offer");
            GameResult.OnRevancheRequested += () => Run(ApplyRevancheRequest, "Rematch offer");
            GameResult.OnNewGameRequested += () => Run(ApplyNewGameRequest, "New game offer");

            Board.GameEnded += ApplyGameResult;
            Board.StatusChanged += text => Setup.StatusText = text;
            Board.SessionOutOfSync += OnSessionResumed;

            // The connection service raises events on the UI thread,
            // so these handlers need no Dispatcher.
            _connection.MoveApplied += move =>
                Run(() => Board.ApplyServerMoveAsync(move), "Opponent move");

            // After a drop, moves, a game start or a game end may have been lost
            _connection.ConnectionLost += () => Board.IsOffline = true;

            _connection.Reconnected += () =>
            {
                Board.IsOffline = false;            // the room seat is ours again
                Run(Board.ResyncAsync, "Resync");
            };

            _connection.GameFinished += result =>
            {
                if (Board.SessionMode == GameSessionMode.Online)
                    ApplyGameResult(result);
            };

            // Opponent offers are handled by the ViewModel too
            _connection.DrawOffered += () => Run(OnDrawOfferedAsync, "Draw answer");
            _connection.RematchOffered += () => Run(OnRematchOfferedAsync, "Rematch answer");
            _connection.NewGameOffered += () => Run(OnNewGameOfferedAsync, "New game answer");
            _connection.NewGameAccepted += ApplyNewGame;

            // A drop auto-reconnect could not fix, and a room that disappeared
            _connection.ConnectionClosed += () => Run(OnConnectionClosedAsync, "Reconnect");
            _connection.RoomLost += () => Run(OnRoomLostAsync, "Room closed");

            SubscribeSessionEvents();
        }

        // An event handler cannot return a Task. Start the task here
        // and catch its error ourselves; otherwise this would be async void.
        private void Run(Func<Task> action, string what) => _ = RunSafeAsync(action, what);

        private async Task RunSafeAsync(Func<Task> action, string what)
        {
            try
            {
                await action();
            }
            catch (Exception ex)
            {
                ClientLog.Error(ex, what);
                Setup.StatusText = $"{what} failed: {ex.Message}";
            }
        }

        private bool _recovering;

        // Auto-reconnect gave up. Ask the player until they
        // get back into the room or give up.
        public async Task OnConnectionClosedAsync()
        {
            if (_recovering ||
                Setup.SelectedMode != GameSessionMode.Online ||
                _connection.CurrentRoomId is null)
                return;

            _recovering = true;
            Board.IsOffline = true;

            try
            {
                while (await _dialogs.ConfirmAsync(ConfirmRequest.ConnectionClosed))
                {
                    try
                    {
                        // Success raises Reconnected → Board.ResyncAsync
                        if (await _connection.ReconnectAsync())
                            return;

                        // The server answered, but the room is gone
                        await OnRoomLostAsync();
                        return;
                    }
                    catch (Exception ex)
                    {
                        // The server is still unreachable: ask again
                        Setup.StatusText = $"Reconnect failed: {ex.Message}";
                    }
                }

                // The token stays in RoomSessionStore: Rejoin after a restart is possible
                _dialogs.ExitApplication();
            }
            finally
            {
                _recovering = false;
            }
        }

        // The room is gone from the server: both players left and the server deleted it,
        // or the server restarted (rooms are not saved to disk).
        public async Task OnRoomLostAsync()
        {
            if (Setup.SelectedMode != GameSessionMode.Online)
                return;

            _connection.ForgetRoom();
            Setup.LeaveRoom();
            Board.FinishGame();                // stop the clocks
            _dialogs.CloseGameResult();

            if (!await _dialogs.ConfirmAsync(ConfirmRequest.RoomLost))
            {
                _dialogs.ExitApplication();
                return;
            }

            // Subscriptions were removed during the game; -= before += prevents a double subscription
            UnsubscribeSessionEvents();
            SubscribeSessionEvents();
            ShowSettings();
        }

        // Online: the server started the game; game number and clocks come from its message
        private void OnSessionReady(GameStartInfo start) =>
            StartSession(start.Room.TimeControl!, start.GameNumber, start.Clock);

        // Local: no server, so no game number and no clock snapshot
        private void OnSessionReadyLocal(TimeControl time) =>
            StartSession(time, gameNumber: null, clock: null);

        private void StartSession(
            TimeControl time,
            int? gameNumber,
            ClockSnapshot? clock)
        {

            GameSessionMode mode = gameNumber is null
                ? GameSessionMode.Local
                : GameSessionMode.Online;

            Board.Start(
                time.Minutes,
                time.IncrementSeconds,
                gameNumber,
                mode);

            // The clocks came with GameStarted, no separate request needed
            if (clock is not null)
                Board.ApplyClockSnapshot(clock);

            ActualSessionState = GameSessionState.Playing;

            UnsubscribeSessionEvents();

            // Starting any game closes both windows that may still
            // be open: the settings (first game) and
            // the previous game's result (rematch).
            _dialogs.CloseSettings();
            _dialogs.CloseGameResult();
        }

        private void OnSessionResumed(GameSnapshot snapshot)
        {
            // The board cannot start without a time control
            if (snapshot.TimeControl is null)
                return;

            try
            {
                // The server runs a game our board does not have
                if (snapshot.GameNumber != Board.GameNumber)
                {
                    Board.Start(
                        snapshot.TimeControl.Minutes,
                        snapshot.TimeControl.IncrementSeconds,
                        snapshot.GameNumber,
                        GameSessionMode.Online);

                    // Position, history and clocks all come from one snapshot
                    Board.RestoreSnapshot(snapshot);

                    ActualSessionState = GameSessionState.Playing;

                    UnsubscribeSessionEvents();
                    _dialogs.CloseSettings();
                    _dialogs.CloseGameResult();
                }

                // The game on the server is already over and we did not know.
                // ApplyGameResult does nothing if the result is already shown.
                if (snapshot.Result is not null)
                   ApplyGameResult(snapshot.Result);

            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Restore failed: {ex.Message}");
            }
            
        }

        [RelayCommand]
        private async Task ApplySettingsAsync(GameSettings? settings)
        {
            if (settings is null)
                return;

            CurrentGameSettings = settings;

            var tc = settings.TimeControl;

            if (Setup.SelectedMode == GameSessionMode.Local)
            {
                Setup.StartLocal(tc);
                return;
            }

            if (Setup.SelectedMode == GameSessionMode.Online)
            {
                await Setup.ConfigureTimeAsync(settings);
            }
        }

        public async Task OnResignRequested()
        {

            if (Setup.SelectedMode == GameSessionMode.Local)
            {
                // Local resignation
                if (await _dialogs.AskWhoResignsAsync() is PieceColor resigned)
                {
                    PieceColor winner = resigned == PieceColor.White
                        ? PieceColor.Black
                        : PieceColor.White;

                    ApplyGameResult(new GameResult(winner, GameEndReason.Resignation));
                }

            }
            if (Setup.SelectedMode == GameSessionMode.Online)
            {   

                try
                {
                    var roomId = Setup.RoomId;

                    if (string.IsNullOrWhiteSpace(roomId))
                        return ;

                    bool accepted = await _connection.TryResignAsync(roomId);

                    if (!accepted)
                        Setup.StatusText = "Resign rejected by server";

                    return;
                }
                catch (Exception ex)
                {
                    Setup.StatusText = $"Resign failed: {ex.Message}";
                    return;
                }

            }
        }

        public async Task OnDrawRequested()
        {
            if (Setup.SelectedMode == GameSessionMode.Local)
            {
                // Local draw
                if (await _dialogs.ConfirmAsync(ConfirmRequest.DrawOffer))
                    ApplyGameResult(new GameResult(null, GameEndReason.DrawAgreement));


            }
            if (Setup.SelectedMode == GameSessionMode.Online)
            {
                try
                {
                    var roomId = Setup.RoomId;

                    if (string.IsNullOrWhiteSpace(roomId))
                        return;

                    bool accepted = await _connection.TryDrawAsync(roomId);

                    if (!accepted)
                        Setup.StatusText = "Draw offer rejected by server";

                    return;
                }
                catch (Exception ex)
                {
                    Setup.StatusText = $"Draw offer failed: {ex.Message}";
                    return;
                }
            }
        }

        public void ApplyGameResult(GameResult? result)
        {
            if (result is null ||
                ActualSessionState != GameSessionState.Playing)
                return;         

            // Title and reason (checkmate, resignation, time, stalemate, agreement)
            GameResult.Apply(result);

            ActualSessionState = GameSessionState.Finished;
            SubscribeSessionEvents();
            Board.FinishGame();
            _dialogs.ShowGameResult(GameResult);
        }

        private async Task ApplyRevancheRequest()
        {
            if (Setup.SelectedMode == GameSessionMode.Local)
            {
                var tc = CurrentGameSettings?.TimeControl;
                if (tc is null) return;

                Setup.StartLocal(tc);
                return;
            }
            else if (Setup.SelectedMode == GameSessionMode.Online)
            {
                try
                {

                    var roomId = Setup.RoomId;

                    if (string.IsNullOrWhiteSpace(roomId))
                        return;

                    bool accepted =
                        await _connection.TryOfferRematchAsync(roomId);

                    if (!accepted)
                        Setup.StatusText = "Rematch offer rejected by server";
                }
                catch (Exception ex)
                {
                    Setup.StatusText = $"Rematch offer failed: {ex.Message}";
                }
            }
        }
        // "New game" from the result window. Locally: straight back to the settings.
        // Online: an offer to the opponent; the settings open on NewGameAccepted.
        private async Task ApplyNewGameRequest()
        {
            if (Setup.SelectedMode == GameSessionMode.Local)
            {
                // Remove the result first so the settings do not open on top of it
                _dialogs.CloseGameResult();
                ShowSettings();
            }
            else if(Setup.SelectedMode == GameSessionMode.Online)
            {
                try{

                    var roomId = Setup.RoomId;

                    if (string.IsNullOrWhiteSpace(roomId))
                        return;

                    bool accepted =
                        await _connection.TryOfferNewGameAsync(roomId);

                    if (!accepted)
                        Setup.StatusText = "New game offer rejected by server";

                }
                catch (Exception ex)
                {
                    Setup.StatusText = $"New game offer failed: {ex.Message}";
                }
            }

        }

        public async Task ApplyDrawAsync()
        {
            try
            {
                var roomId = Setup.RoomId;

                if (string.IsNullOrWhiteSpace(roomId))
                    return;

                bool accepted = await _connection.TryApplyDrawOnline(roomId);

                if (!accepted)
                    Setup.StatusText = "Draw acceptance rejected by server";
            }
            catch (Exception ex)
            {
                Setup.StatusText = $"Draw acceptance failed: {ex.Message}";
            }
        }

        public async Task DeclineDrawAsync()
        {
            if (Board.SessionMode != GameSessionMode.Online)
                return;

            try
            {
                var roomId = Setup.RoomId;

                if (string.IsNullOrWhiteSpace(roomId))
                    return;

                bool declined = await _connection.TryDeclineDrawOnline(roomId);

                if (!declined)
                    Setup.StatusText = "Draw decline rejected by server";
            }
            catch (Exception ex)
            {
                Setup.StatusText = $"Draw decline failed: {ex.Message}";
            }
        }
        public async Task ApplyRematchAsync()
        {
            try
            {
                var roomId = Setup.RoomId;

                if (string.IsNullOrWhiteSpace(roomId))
                    return;

                bool accepted = await _connection.TryAcceptRematchAsync(roomId);

                if (!accepted)
                    Setup.StatusText = "Rematch acceptance rejected by server"; 

            }
            catch (Exception ex)
            {
                Setup.StatusText = $"Rematch acceptance failed: {ex.Message}";
            }
        }

        public async Task DeclineRematchAsync()
        {
            if (Board.SessionMode != GameSessionMode.Online)
                return;

            try
            {
                var roomId = Setup.RoomId;

                if (string.IsNullOrWhiteSpace(roomId))
                    return;

                bool declined = await _connection.TryDeclineRematchAsync(roomId);

                if (!declined)
                    Setup.StatusText = "Rematch decline rejected by server";
            }
            catch (Exception ex)
            {
                Setup.StatusText = $"Rematch decline failed: {ex.Message}";
            }
        }

        // The opponent offered a draw over the network
        private async Task OnDrawOfferedAsync()
        {
            bool accepted = await _dialogs.ConfirmAsync(ConfirmRequest.DrawOffer);

            // While the dialog was open the game may have ended: time, resignation
            if (ActualSessionState != GameSessionState.Playing)
                return;

            if (accepted)
                await ApplyDrawAsync();
            else
                await DeclineDrawAsync();
        }

        // The opponent offered a rematch over the network
        private async Task OnRematchOfferedAsync()
        {
            bool accepted = await _dialogs.ConfirmAsync(ConfirmRequest.RematchOffer);

            if (ActualSessionState != GameSessionState.Finished)
                return;                         // the rematch already started or the session changed

            if (accepted)
                await ApplyRematchAsync();
            else
                await DeclineRematchAsync();
        }

        // Settings: when the window loads and on "New game" (ApplyNewGameRequest)
        public void ShowSettings()
        {
            ActualSessionState = GameSessionState.Setup;
            _dialogs.ShowSettings(this, OnSettingsClosedByUser);
        }

        private void OnSettingsClosedByUser()
        {
            // The settings were closed without starting a game: exit
            if (ActualSessionState == GameSessionState.Setup)
                _dialogs.ExitApplication();
        }


        private async Task OnNewGameOfferedAsync()
        {
            bool accepted = await _dialogs.ConfirmAsync(ConfirmRequest.NewGameOffer);

            if (ActualSessionState != GameSessionState.Finished)
                return;                         // the rematch already started or the session changed
            try
            {
                var roomId = Setup.RoomId;

                if (string.IsNullOrWhiteSpace(roomId))
                    return;

                if (accepted)
                {

                    bool newGameAccepted = await _connection.TryAcceptNewGameAsync(roomId);

                    if (!newGameAccepted)
                        Setup.StatusText = "New game acceptance rejected by server";
                }
                else
                {
                    bool newGameDeclined = await _connection.TryDeclineNewGameAsync(roomId);

                    if (!newGameDeclined)
                        Setup.StatusText = "New game decline rejected by server";
                }
            }
            catch (Exception ex)
            {
                Setup.StatusText = $"New game answer failed: {ex.Message}";
            }

        }

        // The server returned the room to the lobby (RoomUpdated arrived before this message)
        private void ApplyNewGame()
        {
            _dialogs.CloseGameResult();
            ShowSettings();
        }

        private void SubscribeSessionEvents()
        {
            Setup.SessionReady += OnSessionReady;
            Setup.SessionResumed += OnSessionResumed;
            Setup.SessionReadyLocal += OnSessionReadyLocal;            
        }

        private void UnsubscribeSessionEvents()
        {
            Setup.SessionReady -= OnSessionReady;
            Setup.SessionResumed -= OnSessionResumed;
            Setup.SessionReadyLocal -= OnSessionReadyLocal;         
        }


    }
}

