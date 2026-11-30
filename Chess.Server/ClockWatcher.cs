using Chess.Core.Models;
using Microsoft.AspNetCore.SignalR;

namespace Chess.Server
{
    // Background service: notices a fallen flag in running games
    // and sends GameFinished to both players of the room.
    public sealed class ClockWatcher : BackgroundService
    {
        private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(250);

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
                // The server is stopping: normal exit
            }
        }

        // One pass over all rooms. A separate method so that a test
        // can call it directly without waiting for the timer.
        public async Task SweepAsync()
        {
            foreach (var (roomId, room) in _rooms.Snapshot())
            {
                // An error in one room must not stop the service:
                // since .NET 8 an unhandled BackgroundService exception
                // stops the whole server by default.
                try
                {
                    if (room.TryFinishOnTimeout() is { } result)
                        await _hub.Clients.Group(roomId).GameFinished(result);

                    // The host learns that the guest seat is free again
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
