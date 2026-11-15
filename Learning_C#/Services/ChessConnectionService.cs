using Chess.Core.AppConstants;
using Chess.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.AspNetCore.SignalR.Client;
using System.Diagnostics;

namespace Learning_C_.Services
{
    public sealed class ChessConnectionService : IAsyncDisposable
    {

        public PieceColor? CurrentPlayerColor { get; private set; }
        public string? CurrentRoomId { get; private set; }
        private readonly HubConnection _connection;
        public event Action<Position, Position>? MoveAccepted;
        public event Action<int, int>? TimeConfigured;
        public event Action<ChessRoomInfo>? RoomUpdated;
        public event Action<GameStartInfo>? GameStarted;
        public event Action<ClockSnapshot>? ClockUpdated;
        public event Action<GameResult>? GameFinished;
        public event Action? DrawOffered;
        public event Action? RematchOffered;
        public string? RejoinToken { get; private set; }
        public ChessConnectionService(string serverUrl)
        {
            _connection = new HubConnectionBuilder()
                .WithUrl(serverUrl)
                .WithAutomaticReconnect()
                .Build();

            _connection.Reconnecting += error =>
            {
                // В WPF отправим уведомление:
                // Connection lost, attempting reconnect.
                return Task.CompletedTask;
            };

            _connection.Reconnected += async connectionId =>
            {
                bool resumed = await ResumeRoomAsync();

                if (!resumed)
                {
                    // Уведомить UI: восстановление не удалось
                    return;
                }

                // Следующий этап:
                // запросить актуальный GameSnapshot
                // и синхронизировать WPF-доску.
            };

            _connection.On<string>("Pong", message =>
            {
                Debug.WriteLine($"SERVER: {message}");
            });

            _connection.On<Position, Position>(
                "MoveAccepted",
                (from, to) =>
                {

                    MoveAccepted?.Invoke(from, to);
                });

            _connection.On<int, int>(
                "TimeConfigured",
                (minutes, incrementSeconds) =>
                {
                    TimeConfigured?.Invoke(minutes, incrementSeconds);
                });

            _connection.On<ChessRoomInfo>("RoomUpdated", info =>
            {
                RoomUpdated?.Invoke(info);
            });

            _connection.On<GameStartInfo>("GameStarted", info =>
            {
                GameStarted?.Invoke(info);
            });

            _connection.On<ClockSnapshot>(
            "ClockUpdated",
            snapshot => ClockUpdated?.Invoke(snapshot));

            _connection.On<GameResult>(
                "GameFinished", gameResult =>
                {
                    GameFinished?.Invoke(gameResult);
                });

            _connection.On(
                "DrawOffered", 
                () => DrawOffered?.Invoke());

            _connection.On(
                "RematchOffered",
                () => RematchOffered?.Invoke());

        }

        public async Task ConnectAsync()
        {
            if (_connection.State == HubConnectionState.Disconnected)
                await _connection.StartAsync();
        }

        public Task PingAsync()
            => _connection.InvokeAsync("Ping");

        public ValueTask DisposeAsync()
            => _connection.DisposeAsync();

        public Task<bool> SendMoveAsync(
            string roomId,
            Position from,
            Position to)
        {
            return _connection.InvokeAsync<bool>(
                "MakeMove", roomId, from, to);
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

            // Сохраняем сессию между запусками приложения
            RoomSessionStore.Save(
                roomId,
                result.Color,
                result.RejoinToken);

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

        public Task DisconnectAsync()
        {
            return _connection.State == HubConnectionState.Disconnected
                ? Task.CompletedTask
                : _connection.StopAsync();
        }
        public Task<GameSnapshot?> GetGameSnapshotAsync(
                                                        string roomId)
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

    }
}