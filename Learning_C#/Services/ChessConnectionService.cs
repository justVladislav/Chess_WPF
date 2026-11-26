using Chess.Core.AppConstants;
using Chess.Core.Models;
using Microsoft.AspNetCore.SignalR.Client;
using System.Diagnostics;
using static System.Runtime.InteropServices.JavaScript.JSType;

namespace Learning_C_.Services
{
    public sealed class ChessConnectionService : IAsyncDisposable
    {

        // ChessConnectionService — создаётся в потоке UI
        private readonly SynchronizationContext _ui =
            SynchronizationContext.Current
            ?? throw new InvalidOperationException("Сервис нужно создавать в потоке UI");

        private void Raise(Action action) => _ui.Post(_ => action(), null);

        public PieceColor? CurrentPlayerColor { get; private set; }
        public string? CurrentRoomId { get; private set; }
        private readonly HubConnection _connection;
        public event Action<AppliedMove>? MoveApplied;        
        public event Action<ChessRoomInfo>? RoomUpdated;
        public event Action<GameStartInfo>? GameStarted;       
        public event Action<GameResult>? GameFinished;
        public event Action? DrawOffered;
        public event Action? RematchOffered;
        public event Action? DrawDeclined;
        public event Action? RematchDeclined;
        public event Action? NewGameOffered;
        public event Action? NewGameAccepted;
        public event Action? NewGameDeclined;
        public event Action? ConnectionLost;
        public event Action? ConnectionRestored;
        public event Action? ConnectionClosed;
        public event Action? RoomLost;
        // Связь восстановлена, и место в комнате возвращено.
        // За время обрыва клиент мог пропустить любые сообщения.
        public event Action? Reconnected;

        public string? RejoinToken { get; private set; }
        public ChessConnectionService(string serverUrl)
        {
            _connection = new HubConnectionBuilder()
                .WithUrl(serverUrl)
                .WithAutomaticReconnect()
                .Build();

            _connection.Reconnecting += error =>
            {
                try
                {
                    // У нового соединения новый ConnectionId:
                    // сначала возвращаем себе место в комнате.
                    Raise(() => ConnectionLost?.Invoke());
                    return Task.CompletedTask;
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Reconnecting failed: {ex.Message}");
                    return Task.FromException(ex);
                }
             
            };

            _connection.Reconnected += async connectionId =>
            {
                // Связь есть, но место в комнате ещё не возвращено
                Raise(() => ConnectionRestored?.Invoke());

                bool resumed = false;
                try { resumed = await ResumeRoomAsync(); }
                catch (Exception ex) { Debug.WriteLine($"Room resume failed: {ex.Message}"); }

                if (resumed)
                    Raise(() => Reconnected?.Invoke());
                else if (CurrentRoomId is not null)
                    Raise(() => RoomLost?.Invoke());   // «Комната больше не доступна»
            };

            _connection.Closed += (error) =>
            {
                // null — соединение закрыли мы сами (StopAsync/DisposeAsync)
                if (error is not null)
                    Raise(() => ConnectionClosed?.Invoke());

                return Task.CompletedTask;
            };

            _connection.On<AppliedMove>(nameof(IChessClient.MoveApplied),
                move => Raise(() => MoveApplied?.Invoke(move)));

            _connection.On<ChessRoomInfo>(nameof(IChessClient.RoomUpdated),
                info => Raise(() => RoomUpdated?.Invoke(info)));

            _connection.On<GameStartInfo>(nameof(IChessClient.GameStarted),
                start => Raise(() => GameStarted?.Invoke(start)));

            _connection.On<GameResult>(nameof(IChessClient.GameFinished),
                result => Raise(() => GameFinished?.Invoke(result)));

            _connection.On(nameof(IChessClient.RematchOffered),
                () => Raise(() => RematchOffered?.Invoke()));

            _connection.On(nameof(IChessClient.DrawOffered),
                () => Raise(() => DrawOffered?.Invoke()));

            _connection.On(nameof(IChessClient.DrawDeclined),
                () => Raise(() => DrawDeclined?.Invoke()));

            _connection.On(nameof(IChessClient.RematchDeclined),
                () => Raise(() => RematchDeclined?.Invoke()));

            _connection.On(nameof(IChessClient.NewGameOffered),
                () => Raise(() => NewGameOffered?.Invoke()));

            _connection.On(nameof(IChessClient.NewGameAccepted),
                () => Raise(() => NewGameAccepted?.Invoke()));

            _connection.On(nameof(IChessClient.NewGameDeclined),
                () => Raise(() => NewGameDeclined?.Invoke()));

        }

        public async Task ConnectAsync()
        {
            if (_connection.State == HubConnectionState.Disconnected)
                await _connection.StartAsync();
        }

        public ValueTask DisposeAsync()
            => _connection.DisposeAsync();

        public Task<bool> SendMoveAsync(
            string roomId,
            Position from,
            Position to,
            PieceType? promotion = null)
        {
            return _connection.InvokeAsync<bool>(
                "MakeMove", roomId, from, to, promotion);
        }

        public Task<string> CreateRoomAsync()
        {
            return _connection.InvokeAsync<string>("CreateRoom");
        }

        public async Task<PieceColor?> JoinRoomAsync(
            string roomId,
            string? rejoinToken = null)
        {
            roomId = roomId.Trim().ToUpperInvariant();

            var result =
                await _connection.InvokeAsync<RoomJoinResult?>(
                    "JoinRoom",
                    roomId,
                    rejoinToken);

            if (result is null)
                return null;

            CurrentRoomId = roomId;
            CurrentPlayerColor = result.Color;
            RejoinToken = result.RejoinToken;

            // Сохраняем сессию между запусками приложения. Ошибка диска не должна
            // превращать успешный вход в исключение (D5): без файла не будет
            // только Rejoin после перезапуска.
            try
            {
                RoomSessionStore.Save(roomId, result.Color, result.RejoinToken);
            }
            catch (Exception ex)
            {
                ClientLog.Error(ex, "Save room session");
            }

            return result.Color;
        }

        public Task<bool> ConfigureTimeAsync(
                                            string roomId,
                                            GameMode mode,
                                            int minutes,
                                            int incrementSeconds)
        {
            return _connection.InvokeAsync<bool>(
                "ConfigureTime",
                roomId,
                mode,
                minutes,
                incrementSeconds);
        }

        public Task<TimeControl?> GetConfiguredTimeAsync(string roomId)
        {
            return _connection.InvokeAsync<TimeControl?>(
                "GetConfiguredTime", roomId);
        }
        public Task<ChessRoomInfo?> GetRoomInfoAsync(string roomId)
        {
            return _connection.InvokeAsync<ChessRoomInfo?>(
                "GetRoomInfo",
                roomId);
        }

        public Task<bool> StartGameAsync(string roomId)
        {

            return _connection.InvokeAsync<bool>(
                "StartGame",
                roomId);
        }

        public async Task<bool> ReconnectAsync()
        {
            await ConnectAsync();
            Raise(() => ConnectionRestored?.Invoke());

            if (!await ResumeRoomAsync()) return false;

            Raise(() => Reconnected?.Invoke());   // MainWindowViewModel сам сделает Board.ResyncAsync
            return true;
        }

        public async Task<bool> ResumeRoomAsync()
        {
            if (CurrentRoomId is null ||
                RejoinToken is null)
                return false;

            var color = await JoinRoomAsync(
                CurrentRoomId,
                RejoinToken);

            return color is not null;
        }

        // Комнаты на сервере больше нет: возвращаться некуда
        public void ForgetRoom()
        {
            // Токен мёртвой комнаты: Rejoin по нему уже не пройдёт
            if (CurrentRoomId is string roomId && CurrentPlayerColor is PieceColor color)
            {
                try { RoomSessionStore.Delete(roomId, color); }
                catch (Exception ex) { Debug.WriteLine($"Session delete failed: {ex.Message}"); }
            }

            CurrentRoomId = null;
            CurrentPlayerColor = null;
            RejoinToken = null;
        }

        public Task DisconnectAsync()
        {
            return _connection.State == HubConnectionState.Disconnected
                ? Task.CompletedTask
                : _connection.StopAsync();
        }
        public Task<GameSnapshot?> GetGameSnapshotAsync(string roomId)
        {
            return _connection.InvokeAsync<GameSnapshot?>(
                "GetGameSnapshot",
                roomId);
        }

        public Task<ClockSnapshot?> GetClockSnapshotAsync(string roomId)
        {
            return _connection.InvokeAsync<ClockSnapshot?>(
                "GetClockSnapshot", roomId);
        }

        public Task<bool> TryResignAsync(string roomId)
        {
            return _connection.InvokeAsync<bool>(
                "Resign", roomId);
        }

        public Task<bool> TryDrawAsync(string roomId)
        {
            return _connection.InvokeAsync<bool>(
                "OfferDraw", roomId);
        }

        public Task<bool> TryApplyDrawOnline(string roomId)
        {
            return _connection.InvokeAsync<bool>(
                    "ApplyDraw", roomId);
        }

        public Task<bool> TryDeclineDrawOnline(string roomId)
        {
            return _connection.InvokeAsync<bool>(
                "DeclineDraw", roomId);
        }

        public Task<bool> TryOfferRematchAsync(string roomId)
        {
            return _connection.InvokeAsync<bool>(
                "OfferRematch", roomId);
        }

        public Task<bool> TryAcceptRematchAsync(string roomId)
        {
            return _connection.InvokeAsync<bool>(
                "AcceptRematch", roomId);
        }

        public Task<bool> TryDeclineRematchAsync(string roomId)
        {
            return _connection.InvokeAsync<bool>(
                "DeclineRematch", roomId);
        }

        public Task<bool> TryOfferNewGameAsync(string roomId)
        {
            return _connection.InvokeAsync<bool>
                ("OfferNewGame", roomId);
        }

        public Task<bool> TryAcceptNewGameAsync(string roomId)
        {
            return _connection.InvokeAsync<bool>
                 ("AcceptNewGame", roomId);
        }
        public Task<bool> TryDeclineNewGameAsync(string roomId)
        {
            return _connection.InvokeAsync<bool>
                 ("DeclineNewGame", roomId);
        }


    }
}