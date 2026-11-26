using Chess.Core.Models;
using Microsoft.AspNetCore.SignalR;

namespace Chess.Server
{
    // Фоновая служба: замечает упавший флаг в идущих партиях
    // и рассылает GameFinished обоим игрокам комнаты.
    public sealed class ClockWatcher : BackgroundService
    {
        private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(250);

        // Сколько место ушедшего из лобби гостя ждёт его возвращения.
        // Автопереподключение клиента по умолчанию пробует через 0, 2, 10
        // и 30 с — всего около 42 с; держим место дольше последней попытки.

        private readonly ChessRoomManager _rooms;
        private readonly IHubContext<ChessHub, IChessClient> _hub;
        private readonly ILogger<ClockWatcher> _logger;

        public ClockWatcher(
            ChessRoomManager rooms,
            IHubContext<ChessHub, IChessClient> hub,
            ILogger<ClockWatcher> logger)
        {
            _rooms = rooms;
            _hub = hub;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            using var timer = new PeriodicTimer(Interval);

            try
            {
                while (await timer.WaitForNextTickAsync(stoppingToken))
                    await SweepAsync();
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Сервер останавливается — нормальный выход
            }
        }

        // Один проход по всем комнатам. Отдельным методом — чтобы тест
        // мог вызвать его сам, не дожидаясь таймера.
        public async Task SweepAsync()
        {
            foreach (var (roomId, room) in _rooms.Snapshot())
            {
                // Ошибка в одной комнате не должна останавливать службу:
                // в .NET 8+ необработанное исключение BackgroundService
                // по умолчанию останавливает весь сервер.
                try
                {
                    if (room.TryFinishOnTimeout() is { } result)
                        await _hub.Clients.Group(roomId).GameFinished(result);

                    // Хост узнаёт, что место гостя снова свободно
                    if (room.TryReleaseAbandonedGuest())
                        await _hub.Clients.Group(roomId).RoomUpdated(room.GetInfo(roomId));

                    if (room.TryReleaseAbandonedRoom())
                        _rooms.DeleteRoom(roomId);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "Room check failed in room {RoomId}", roomId);
                }
            }
        }
    }
}
