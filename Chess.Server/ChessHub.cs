using Chess.Core.AppConstants;
using Chess.Core.Models;
using Microsoft.AspNetCore.SignalR;

namespace Chess.Server
{


    public class ChessHub : Hub<IChessClient>
    {

        private readonly ChessRoomManager _rooms;
        private readonly ILogger<ChessHub> _logger;

        public ChessHub(ChessRoomManager rooms, ILogger<ChessHub> logger)
        {
            _rooms = rooms;
            _logger = logger;
        }

        private ChessRoom? FindRoom(ref string roomId)
        {
            if (string.IsNullOrWhiteSpace(roomId))
                return null;

            roomId = roomId?.Trim().ToUpperInvariant() ?? "";
            return _rooms.TryGetRoom(roomId, out var room) ? room : null;
        }


        public async Task<bool> MakeMove(
            string roomId,
            Position from,
            Position to,
            PieceType? promotion = null)
        {

            if (FindRoom(ref roomId) is not { } room)
                return false;

            AppliedMove? move = room.TryMakeMove(Context.ConnectionId, from, to, promotion);

            if (move is null)
            {
                // Ход мог не пройти потому, что флаг упал между тиками ClockWatcher.
                // Тогда сообщаем результат сразу, не дожидаясь следующего тика.
                if (room.TryFinishOnTimeout() is { } timeout)
                    await Clients.Group(roomId).GameFinished(timeout);

                return false;
            }

            await Clients.Group(roomId).MoveApplied(move);   // одно сообщение вместо двух
            return true;

        }

        public string CreateRoom()
        {
            return _rooms.CreateRoom();
        }

        public async Task<RoomJoinResult?> JoinRoom(
            string roomId,
            string? rejoinToken = null)
        {
            if (FindRoom(ref roomId) is not { } room)
                return null;

            if (_rooms.IsBoundToOtherRoom(Context.ConnectionId, roomId))
                return null;

            var result = room.TryJoin(
                Context.ConnectionId,
                rejoinToken,
                out var previousConnectionId);

            if (result is null)
                return null;

            if (previousConnectionId is not null &&
                previousConnectionId != Context.ConnectionId)
            {
                await Groups.RemoveFromGroupAsync(
                    previousConnectionId, roomId);
            }

            _rooms.Bind(Context.ConnectionId, roomId, previousConnectionId);

            await Groups.AddToGroupAsync(
                Context.ConnectionId, roomId);

            await Clients.Group(roomId).
                RoomUpdated(room.GetInfo(roomId));

            return result;
        }

        public async Task<bool> ConfigureTime(
        string roomId,
        GameMode mode,
        int minutes,
        int incrementSeconds)
        {
            if (FindRoom(ref roomId) is not { } room)
                return false;

            if (!room.TryConfigureTime(
                Context.ConnectionId,
                mode,
                minutes,
                incrementSeconds))
                return false;

            //await Clients.Group(roomId).SendAsync(
            //    "TimeConfigured",
            //    minutes,
            //    incrementSeconds);

            await Clients.Group(roomId).
                RoomUpdated(room.GetInfo(roomId));

            return true;
        }

        public TimeControl? GetConfiguredTime(string roomId)
        {
            if (FindRoom(ref roomId) is not { } room)
                return null;

            return room.TryGetConfiguredTime();
        }

        public ChessRoomInfo? GetRoomInfo(string roomId)
        {
            if (FindRoom(ref roomId) is not { } room)
                return null;

            return room.GetInfo(roomId);
        }
        public async Task<bool> StartGame(string roomId)
        {
            if (FindRoom(ref roomId) is not { } room)
                return false;

            GameStartInfo? start = room.TryStartGame(Context.ConnectionId, roomId);

            if (start is null)
                return false;

            await Clients.Group(roomId).
                GameStarted(start);

            return true;
        }

        public override async Task OnDisconnectedAsync(
            Exception? exception)
        {
            var affectedRoom =
                _rooms.MarkDisconnected(Context.ConnectionId);

            if (affectedRoom is not null)
            {
                var roomId = affectedRoom.Value.RoomId;
                var info = affectedRoom.Value.Room.GetInfo(roomId);

                affectedRoom.Value.Room.CheckPlayersOnline();

                _logger.LogInformation(
                    "Connection {ConnectionId} left room {RoomId}. White online: {WhiteOnline}, black online: {BlackOnline}",
                    Context.ConnectionId, roomId, info.WhiteOnline, info.BlackOnline);

                await Clients.Group(roomId).
                    RoomUpdated(info);
            }

            // Для любого соединения, а не только для бывшего в комнате
            await base.OnDisconnectedAsync(exception);
        }

        public GameSnapshot? GetGameSnapshot(string roomId)
        {
            if (FindRoom(ref roomId) is not { } room)
                return null;

            return room.TryGetSnapshot(
                Context.ConnectionId,
                roomId);
        }

        public ClockSnapshot? GetClockSnapshot(string roomId)
        {
            if (FindRoom(ref roomId) is not { } room)
                return null;

            return room.TryGetClockSnapshot(Context.ConnectionId);
        }

        public async Task<bool> Resign(string roomId)
        {
            if (FindRoom(ref roomId) is not { } room)
                return false;

            var result = room.TryResign(Context.ConnectionId);

            if (result is null)
                return false;

            await Clients.Group(roomId).
                GameFinished(result);

            return true;
        }

        public async Task<bool> OfferDraw(string roomId)
        {
            if (FindRoom(ref roomId) is not { } room)
                return false;

            var opponentId = room.TryOfferDraw(Context.ConnectionId);

            if (opponentId is null)
                return false;

            //await Clients.Client(opponentId).SendAsync("DrawOffered");

            await Clients.Client(opponentId).DrawOffered();

            return true;
        }

        public async Task<bool> ApplyDraw(string roomId)
        {
            if (FindRoom(ref roomId) is not { } room)
                return false;

            GameResult? result = room.TryAcceptDraw(Context.ConnectionId);

            if (result is null)
                return false;

            //await Clients.Group(roomId).SendAsync("GameFinished", result);

            await Clients.Group(roomId).
                GameFinished(result);

            return true;
        }

        public async Task<bool> DeclineDraw(string roomId)
        {
            if (FindRoom(ref roomId) is not { } room)
                return false;

            string? offeredFrom = room.TryDeclineDraw(Context.ConnectionId);

            if (offeredFrom is null)
                return false;

            await Clients.Client(offeredFrom).DrawDeclined();

            return true;
        }

        public async Task<bool> OfferRematch(string roomId)
        {
            if (FindRoom(ref roomId) is not { } room)
                return false;

            GameStartInfo? start = null;
            var opponentId = room.TryOfferRematch(Context.ConnectionId, roomId, out start);

            if(start is not null)
            {
                await Clients.Group(roomId).
                    GameStarted(start);

                return true;
            }

            if (opponentId is null)
                return false;

            //await Clients.Client(opponentId).SendAsync("RematchOffered");

            await Clients.Client(opponentId).RematchOffered();

            return true;
        }

        public async Task<bool> AcceptRematch(string roomId)
        {
            if (FindRoom(ref roomId) is not { } room)
                return false;

            GameStartInfo? start = room.TryAcceptRematch(Context.ConnectionId, roomId);

            if (start is null)
                return false;

            //await Clients.Group(roomId).SendAsync("GameStarted", start);
            await Clients.Group(roomId).
                GameStarted(start);
            return true;
        }


        public async Task<bool> DeclineRematch(string roomId)
        {
            if (FindRoom(ref roomId) is not { } room)
                return false;

            string? offeredFrom = room.TryDeclineRematch(Context.ConnectionId);

            if (offeredFrom is null)
                return false;

            await Clients.Client(offeredFrom).RematchDeclined();

            return true;

        }

        public async Task<bool> OfferNewGame(string roomId)
        {
            if (FindRoom(ref roomId) is not { } room)
                return false;


            string? opponentId = room.TryOfferNewGame(Context.ConnectionId);

            if (opponentId is null) return false;

            await Clients.Client(opponentId).NewGameOffered();

            return true;


        }

        public async Task<bool> AcceptNewGame(string roomId)
        {
            if (FindRoom(ref roomId) is not { } room)
                return false;

            bool accepted = room.TryAcceptNewGame(Context.ConnectionId);

            if (!accepted) return false;

            await Clients.Group(roomId).
                    RoomUpdated(room.GetInfo(roomId));

            await Clients.Group(roomId).NewGameAccepted();

            return true;


        }

        public async Task<bool> DeclineNewGame(string roomId)
        {
            if (FindRoom(ref roomId) is not { } room)
                return false;

           string? opponentId = room.TryDeclineNewGame(Context.ConnectionId);

            if (opponentId is null) return false;

            await Clients.Client(opponentId).NewGameDeclined();

            return true;


        }
    }
}
