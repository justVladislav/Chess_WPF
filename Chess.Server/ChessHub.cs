using Chess.Core.AppConstants;
using Chess.Core.Models;
using Microsoft.AspNetCore.SignalR;

namespace Chess.Server
{
    public class ChessHub : Hub<IChessClient>
    {
    
        private readonly ChessRoomManager _rooms;

        public ChessHub(ChessRoomManager rooms)
        {
            _rooms = rooms;
        }
        //public Task Ping()
        //{
        //    return Clients.Caller.SendAsync(
        //        "Pong",
        //        "Server connected");
        //}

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
                return false;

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

            // То же сообщение, что и в AcceptRematch: состояние комнаты,
            // номер партии и часы приходят клиентам одним пакетом.
            //await Clients.Group(roomId).SendAsync("GameStarted", start);

            await Clients.Group(roomId).
                GameStarted(start);

            return true;
        }

        public override async Task OnDisconnectedAsync(
            Exception? exception)
        {
            var affectedRooms =
                _rooms.MarkDisconnected(Context.ConnectionId);

            foreach (var (roomId, room) in affectedRooms)
            {
                var info = room.GetInfo(roomId);

                Console.WriteLine(
                    $"Disconnected from room {roomId}: " +
                    $"{Context.ConnectionId}");

                Console.WriteLine(
                    $"WhiteOnline: {info.WhiteOnline}, " +
                    $"BlackOnline: {info.BlackOnline}");

                await Clients.Group(roomId).
                    RoomUpdated(info);
            }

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

        public Task<bool> DeclineDraw(string roomId)
        {
            if (FindRoom(ref roomId) is not { } room)
                return Task.FromResult(false);

            bool declined = room.TryDeclineDraw(Context.ConnectionId);

            return Task.FromResult(declined);
        }

        public async Task<bool> OfferRematch(string roomId)
        {
            if (FindRoom(ref roomId) is not { } room)
                return false;

            var opponentId = room.TryOfferRematch(Context.ConnectionId);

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


        public Task<bool> DeclineRematch(string roomId)
        {
            if (FindRoom(ref roomId) is not { } room)
                return Task.FromResult(false);

            bool declined = room.TryDeclineRematch(Context.ConnectionId);

            return Task.FromResult(declined);

        }
    }
}
