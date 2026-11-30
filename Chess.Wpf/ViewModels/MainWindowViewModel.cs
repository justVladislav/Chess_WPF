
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

            // Асинхронные обработчики запускаются через Run: исключение внутри
            // попадёт в журнал и строку статуса, а не уронит приложение (D1)
            Board.ResignRequested += () => Run(OnResignRequested, "Resign");
            Board.DrawRequested += () => Run(OnDrawRequested, "Draw offer");
            GameResult.OnRevancheRequested += () => Run(ApplyRevancheRequest, "Rematch offer");
            GameResult.OnNewGameRequested += () => Run(ApplyNewGameRequest, "New game offer");

            Board.GameEnded += ApplyGameResult;
            Board.StatusChanged += text => Setup.StatusText = text;
            Board.SessionOutOfSync += OnSessionResumed;

            // Сервис соединения сам поднимает события в потоке UI,
            // поэтому Dispatcher в этих обработчиках не нужен.
            _connection.MoveApplied += move =>
                Run(() => Board.ApplyServerMoveAsync(move), "Opponent move");

            // После обрыва связи могли потеряться ходы, старт или конец партии
            _connection.ConnectionLost += () => Board.IsOffline = true;

            _connection.Reconnected += () =>
            {
                Board.IsOffline = false;            // место в комнате снова наше
                Run(Board.ResyncAsync, "Resync");
            };

            _connection.GameFinished += result =>
            {
                if (Board.SessionMode == GameSessionMode.Online)
                    ApplyGameResult(result);
            };

            // Предложения соперника теперь тоже обрабатывает ViewModel
            _connection.DrawOffered += () => Run(OnDrawOfferedAsync, "Draw answer");
            _connection.RematchOffered += () => Run(OnRematchOfferedAsync, "Rematch answer");
            _connection.NewGameOffered += () => Run(OnNewGameOfferedAsync, "New game answer");
            _connection.NewGameAccepted += ApplyNewGame;

            // Обрыв, который автопереподключение не вылечило, и пропавшая комната
            _connection.ConnectionClosed += () => Run(OnConnectionClosedAsync, "Reconnect");
            _connection.RoomLost += () => Run(OnRoomLostAsync, "Room closed");

            SubscribeSessionEvents();
        }

        // Обработчик события не может вернуть Task. Задачу запускаем здесь
        // и ловим её ошибку сами — иначе это был бы async void.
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

        // Автопереподключение исчерпало попытки. Спрашиваем игрока, пока он
        // не вернётся в комнату или не откажется.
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
                        // Успех поднимет Reconnected → Board.ResyncAsync
                        if (await _connection.ReconnectAsync())
                            return;

                        // Сервер ответил, но комнаты у него уже нет
                        await OnRoomLostAsync();
                        return;
                    }
                    catch (Exception ex)
                    {
                        // Сервер всё ещё недоступен — спросим снова
                        Setup.StatusText = $"Reconnect failed: {ex.Message}";
                    }
                }

                // Токен остаётся в RoomSessionStore: Rejoin после перезапуска возможен
                _dialogs.ExitApplication();
            }
            finally
            {
                _recovering = false;
            }
        }

        // Комнаты на сервере нет: оба игрока ушли и сервер её удалил,
        // или сервер перезапустился (снимков комнат на диске пока нет).
        public async Task OnRoomLostAsync()
        {
            if (Setup.SelectedMode != GameSessionMode.Online)
                return;

            _connection.ForgetRoom();
            Setup.LeaveRoom();
            Board.FinishGame();                // остановить часы
            _dialogs.CloseGameResult();

            if (!await _dialogs.ConfirmAsync(ConfirmRequest.RoomLost))
            {
                _dialogs.ExitApplication();
                return;
            }

            // Во время партии подписки были сняты; -= перед += не даёт подписаться дважды
            UnsubscribeSessionEvents();
            SubscribeSessionEvents();
            ShowSettings();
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

            // Заголовок и причина (мат, сдача, время, пат, соглашение)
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
        // «Новая партия» из окна результата. Локально — сразу обратно к настройкам.
        // Онлайн — предложение сопернику; настройки откроются по NewGameAccepted.
        private async Task ApplyNewGameRequest()
        {
            if (Setup.SelectedMode == GameSessionMode.Local)
            {
                // Сначала убрать результат, чтобы настройки не открылись поверх него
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

        // Настройки: при загрузке окна и по «Новой партии» (ApplyNewGameRequest)
        public void ShowSettings()
        {
            ActualSessionState = GameSessionState.Setup;
            _dialogs.ShowSettings(this, OnSettingsClosedByUser);
        }

        private void OnSettingsClosedByUser()
        {
            // Настройки закрыли, так и не начав партию, — выходим
            if (ActualSessionState == GameSessionState.Setup)
                _dialogs.ExitApplication();
        }


        private async Task OnNewGameOfferedAsync()
        {
            bool accepted = await _dialogs.ConfirmAsync(ConfirmRequest.NewGameOffer);

            if (ActualSessionState != GameSessionState.Finished)
                return;                         // реванш уже начался или сессия сменилась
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

        // Сервер вернул комнату в лобби (RoomUpdated пришёл перед этим сообщением)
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

