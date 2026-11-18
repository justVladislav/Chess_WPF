
using Chess.Core.AppConstants;
using Chess.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel; 
using CommunityToolkit.Mvvm.Input;
using Learning_C_.Services;
using System.Diagnostics;


namespace Learning_C_.ViewModels
{

    public partial class MainWindowViewModel : ObservableObject
    {
        private readonly IDialogService _dialogs;
        public GameSetupViewModel Setup { get; }
        public ChessBoardViewModel Board { get; }

        [ObservableProperty]
        private GameResultViewModel _GameResult;
        public event Action? GameFinished;
        public event Action? ShowDrawOfferView;
        public event Action? ResignRequestedLocal;
        public event Action? ShowSettingsView;    
        public event Action? CloseSettingsView;    
        public event Action? CloseGameResultRequested;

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

            GameResult = new GameResultViewModel();
            _connection = connection;

            Board.ResignRequested += async ()
                => await OnResignRequested(); 
            Board.DrawRequested += async()
                => await OnDrawRequested();
            GameResult.OnRevancheRequested += async ()
                => await ApplyRevancheRequest();
            GameResult.OnNewGameRequested += async ()
                => await ApplyNewGameRequest();
            Board.GameEnded += ApplyGameResult;
            Board.SessionOutOfSync += OnSessionResumed;

            // Сервис соединения сам поднимает события в потоке UI,
            // поэтому Dispatcher в этих обработчиках не нужен.
            _connection.MoveApplied += async move =>
                await Board.ApplyServerMoveAsync(move);

            // После обрыва связи могли потеряться ходы, старт или конец партии
            _connection.Reconnected += async () =>
                await Board.ResyncAsync();

            _connection.GameFinished += result =>
            {
                if (Board.SessionMode == GameSessionMode.Online)
                    ApplyGameResult(result);
            };

            // Предложения соперника теперь тоже обрабатывает ViewModel
            _connection.DrawOffered += async () => await OnDrawOfferedAsync();
            _connection.RematchOffered += async () => await OnRematchOfferedAsync();


            SubscribeSessionEvents();
        }

        // Онлайн: партию начал сервер, номер партии и часы — из его сообщения
        private void OnSessionReady(GameStartInfo start) =>
            StartSession(start.Room.TimeControl!, start.GameNumber, start.Clock);

        // Локально: сервера нет, поэтому нет ни номера партии, ни снимка часов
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

            // Часы пришли вместе с GameStarted, отдельный запрос не нужен
            if (clock is not null)
                Board.ApplyClockSnapshot(clock);

            ActualSessionState = GameSessionState.Playing;

            UnsubscribeSessionEvents();

            // Старт любой партии закрывает оба окна, которые могли
            // остаться открытыми: настройки (первая партия) и
            // результат прошлой партии (реванш).
            //CloseSettingsView?.Invoke();
            //_ = CloseGameResultView();
            _dialogs.CloseSettings();
            _dialogs.CloseGameResult();



        }

        private void OnSessionResumed(GameSnapshot snapshot)
        {
            // Без контроля времени доску не запустить
            if (snapshot.TimeControl is null)
                return;

            try
            {
                // На сервере идёт партия, которой у нас на доске нет
                if (snapshot.GameNumber != Board.GameNumber)
                {
                    Board.Start(
                        snapshot.TimeControl.Minutes,
                        snapshot.TimeControl.IncrementSeconds,
                        snapshot.GameNumber,
                        GameSessionMode.Online);

                    // Позиция, история и часы — всё из одного снимка
                    Board.RestoreSnapshot(snapshot);

                    ActualSessionState = GameSessionState.Playing;

                    UnsubscribeSessionEvents();
                    //CloseSettingsView?.Invoke();
                    //_ = CloseGameResultView();
                    _dialogs.CloseSettings();
                    _dialogs.CloseGameResult();

                }

                // Партия на сервере уже окончена, а мы об этом не знали.
                // ApplyGameResult сам ничего не делает, если результат уже показан.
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

        public async Task CloseGameResultView()
        {
            CloseGameResultRequested?.Invoke();
        }

        public async Task OnResignRequested()
        {

            if (Setup.SelectedMode == GameSessionMode.Local)
            {
                // Локальная сдача: раньше победителя вычисляло окно
                // (ветка Local в OnResignRequested)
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
                        Setup.StatusText = "Server rejected requested Resign";

                    return;
                }
                catch (Exception ex)
                {
                    Setup.StatusText = $"Configuration error: {ex.Message}";
                    return;
                }

            }
        }

        public async Task OnDrawRequested()
        {
            if (Setup.SelectedMode == GameSessionMode.Local)
            {
                // Локальная ничья (ветка Local в OnDrawRequested)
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
                        Setup.StatusText = "Server rejected requested Draw Offer";

                    return;
                }
                catch (Exception ex)
                {
                    Setup.StatusText = $"Configuration error: {ex.Message}";
                    return;
                }
            }
        }

        public void ApplyGameResult(GameResult? result)
        {
            if (result is null ||
                ActualSessionState != GameSessionState.Playing)
                return;         

            GameResult.IsDraw = result?.IsDraw;

            if(GameResult.IsDraw != true)
                GameResult.WinnerTitle =
                    result?.Winner == PieceColor.White
                                    ? "White Player Wins"
                                    : "Black Player Wins";


            ActualSessionState = GameSessionState.Finished;
            SubscribeSessionEvents();
            Board.Finish_Game();
            //GameFinished?.Invoke();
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
                        Setup.StatusText = "Server rejected offered rematch";
                }
                catch (Exception ex)
                {
                    Setup.StatusText = $"Start error: {ex.Message}";
                }
            }
        }
        private async Task ApplyNewGameRequest()
        {
            if (Setup.SelectedMode == GameSessionMode.Local)
            {
                ShowSettingsView?.Invoke();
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
                    Setup.StatusText = "Server rejected accepted Draw Offer";
            }
            catch (Exception ex)
            {
                Setup.StatusText = $"Draw Acception Failed: {ex.Message}";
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
                    Setup.StatusText = "Server rejected Draw Decline";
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
                    Setup.StatusText = "Server rejected an offered Rematch"; 

            }
            catch (Exception ex)
            {
                Setup.StatusText = $"Server Failed: {ex.Message}";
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
                    Setup.StatusText = "Server rejected Draw Decline";
            }
            catch (Exception ex)
            {
                Setup.StatusText = $"Draw decline failed: {ex.Message}";
            }
        }

        // Ничью предложил соперник по сети
        private async Task OnDrawOfferedAsync()
        {
            bool accepted = await _dialogs.ConfirmAsync(ConfirmRequest.DrawOffer);

            // Пока окно было открыто, партия могла закончиться: время, сдача
            if (ActualSessionState != GameSessionState.Playing)
                return;

            if (accepted)
                await ApplyDrawAsync();
            else
                await DeclineDrawAsync();
        }

        // Реванш предложил соперник по сети
        private async Task OnRematchOfferedAsync()
        {
            bool accepted = await _dialogs.ConfirmAsync(ConfirmRequest.RematchOffer);

            if (ActualSessionState != GameSessionState.Finished)
                return;                         // реванш уже начался или сессия сменилась

            if (accepted)
                await ApplyRematchAsync();
            else
                await DeclineRematchAsync();
        }

        // Окно вызывает это один раз при загрузке; ApplyNewGameRequest — вместо
        // ShowSettingsView?.Invoke()
        public void ShowSettings()
        {
            ActualSessionState = GameSessionState.Setup;
            _dialogs.ShowSettings(this, OnSettingsClosedByUser);
        }

        // Раньше это решал OnSettingsViewClosed в окне
        private void OnSettingsClosedByUser()
        {
            // Настройки закрыли, так и не начав партию, — выходим
            if (ActualSessionState == GameSessionState.Setup)
                _dialogs.ExitApplication();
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

