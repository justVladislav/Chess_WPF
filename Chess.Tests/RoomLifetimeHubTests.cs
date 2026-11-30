using Chess.Core.Models;
using Chess.Server;
using Chess.Tests.Support;

namespace Chess.Tests
{
    // Hub and ChessRoomManager level:
    // the "connection → room" map, disconnects only from one's own room,
    // and removing abandoned rooms with the same sweep ClockWatcher does.
    public class RoomLifetimeHubTests
    {
        private const string White = "conn-white";
        private const string Black = "conn-black";
        private const string Outsider = "conn-outsider";

        private static readonly TimeSpan OneSecond = TimeSpan.FromSeconds(1);

        private readonly ManualTimeProvider _time = new();
        private readonly FakeHubEnvironment _env;

        public RoomLifetimeHubTests()
        {
            _env = new FakeHubEnvironment(_time);
        }

        // One ClockWatcher pass over the rooms: the same calls in the same order
        private void Sweep()
        {
            foreach (var (roomId, room) in _env.Rooms.Snapshot())
            {
                room.TryReleaseAbandonedGuest();

                if (room.TryReleaseAbandonedRoom())
                    _env.Rooms.DeleteRoom(roomId);
            }
        }

        private bool RoomExists(string roomId) =>
            _env.Rooms.TryGetRoom(roomId, out _);

        private ChessRoomInfo Info(string roomId)
        {
            Assert.True(_env.Rooms.TryGetRoom(roomId, out ChessRoom? room));
            return room!.GetInfo(roomId);
        }

        private async Task<(string RoomId, string WhiteToken, string BlackToken)> CreateRoomWithPlayersAsync(
            string white = White,
            string black = Black)
        {
            string roomId = _env.HubFor(white).CreateRoom();

            RoomJoinResult? w = await _env.HubFor(white).JoinRoom(roomId);
            RoomJoinResult? b = await _env.HubFor(black).JoinRoom(roomId);
            Assert.NotNull(w);
            Assert.NotNull(b);
            Assert.True(await _env.HubFor(white).ConfigureTime(roomId, GameMode.Blitz, 3, 0));

            _env.ForgetDeliveries();
            return (roomId, w.RejoinToken, b.RejoinToken);
        }

        #region Room deletion

        [Fact]
        public void Sweep_DeletesRoomNobodyJoined_AfterLobbyGrace()
        {
            string roomId = _env.HubFor(White).CreateRoom();

            _time.Advance(ChessRoom.LobbyGrace - OneSecond);
            Sweep();
            Assert.True(RoomExists(roomId));

            _time.Advance(OneSecond);
            Sweep();
            Assert.False(RoomExists(roomId));
        }

        [Fact]
        public async Task Sweep_EmptyLobby_LifetimeCountsFromLastDisconnect()
        {
            var (roomId, _, _) = await CreateRoomWithPlayersAsync();

            // OnDisconnectedAsync sets the timestamp, not the room constructor
            _time.Advance(TimeSpan.FromSeconds(80));
            await _env.HubFor(White).OnDisconnectedAsync(null);
            await _env.HubFor(Black).OnDisconnectedAsync(null);

            _time.Advance(ChessRoom.LobbyGrace - OneSecond);
            Sweep();
            Assert.True(RoomExists(roomId));

            _time.Advance(OneSecond);
            Sweep();
            Assert.False(RoomExists(roomId));
        }

        [Fact]
        public async Task Sweep_KeepsLobbyWhileHostIsOnline()
        {
            string roomId = _env.HubFor(White).CreateRoom();
            Assert.NotNull(await _env.HubFor(White).JoinRoom(roomId));

            _time.Advance(TimeSpan.FromHours(1));
            Sweep();

            Assert.True(RoomExists(roomId));
        }

        [Fact]
        public async Task Sweep_FinishedGame_PlayerCanReturnWithinGameGrace()
        {
            var (roomId, whiteToken, _) = await CreateRoomWithPlayersAsync();
            Assert.True(await _env.HubFor(White).StartGame(roomId));
            Assert.True(await _env.HubFor(Black).Resign(roomId));
            await _env.HubFor(White).OnDisconnectedAsync(null);
            await _env.HubFor(Black).OnDisconnectedAsync(null);

            _time.Advance(ChessRoom.GameGrace - OneSecond);
            Sweep();
            Assert.True(RoomExists(roomId));

            RoomJoinResult? back = await _env.HubFor("conn-white-2").JoinRoom(roomId, whiteToken);
            Assert.NotNull(back);
            Assert.True(back.Resumed);
            Assert.Equal(PieceColor.White, back.Color);
        }

        [Fact]
        public async Task Sweep_FinishedGame_DeletedAfterGameGrace_TokenNoLongerWorks()
        {
            var (roomId, whiteToken, _) = await CreateRoomWithPlayersAsync();
            Assert.True(await _env.HubFor(White).StartGame(roomId));
            Assert.True(await _env.HubFor(Black).Resign(roomId));
            await _env.HubFor(White).OnDisconnectedAsync(null);
            await _env.HubFor(Black).OnDisconnectedAsync(null);

            _time.Advance(ChessRoom.GameGrace);
            Sweep();

            Assert.False(RoomExists(roomId));
            Assert.Null(await _env.HubFor("conn-white-2").JoinRoom(roomId, whiteToken));
        }

        [Fact]
        public async Task Sweep_DeletesOnlyAbandonedRooms()
        {
            string empty = _env.HubFor(Outsider).CreateRoom();
            var (busy, _, _) = await CreateRoomWithPlayersAsync();

            _time.Advance(ChessRoom.LobbyGrace);
            Sweep();

            Assert.False(RoomExists(empty));
            Assert.True(RoomExists(busy));
            Assert.True(await _env.HubFor(White).StartGame(busy));
        }

#endregion

        #region One connection, one room

        [Fact]
        public async Task JoinRoom_SameRoomTwice_ReturnsSameSeat()
        {
            string roomId = _env.HubFor(White).CreateRoom();

            RoomJoinResult? first = await _env.HubFor(White).JoinRoom(roomId);
            RoomJoinResult? second = await _env.HubFor(White).JoinRoom(roomId);

            Assert.NotNull(first);
            Assert.NotNull(second);
            Assert.Equal(PieceColor.White, second.Color);
            Assert.Equal(first.RejoinToken, second.RejoinToken);
        }

        [Fact]
        public async Task JoinRoom_SecondRoomFromSameConnection_IsRejected()
        {
            var (first, _, _) = await CreateRoomWithPlayersAsync();
            string second = _env.HubFor(Outsider).CreateRoom();

            Assert.Null(await _env.HubFor(White).JoinRoom(second));

            // In the second room the seat is free, in the first the player is seated
            Assert.False(Info(second).HasWhite);
            Assert.True(Info(first).WhiteOnline);
        }

#endregion

        #region Disconnect

        [Fact]
        public async Task OnDisconnected_AffectsOnlyOwnRoom()
        {
            var (roomA, _, _) = await CreateRoomWithPlayersAsync(White, Black);
            var (roomB, _, _) = await CreateRoomWithPlayersAsync("conn-white-b", "conn-black-b");

            await _env.HubFor(Black).OnDisconnectedAsync(null);

            ChessRoomInfo info = Assert.IsType<ChessRoomInfo>(
                Assert.Single(_env.ReceivedBy(White)).Payload);
            Assert.False(info.BlackOnline);

            Assert.Empty(_env.ReceivedBy("conn-white-b"));
            Assert.Empty(_env.ReceivedBy("conn-black-b"));
            Assert.True(Info(roomB).WhiteOnline);
            Assert.True(Info(roomB).BlackOnline);
            Assert.False(Info(roomA).BlackOnline);
        }

        [Fact]
        public async Task OnDisconnected_ConnectionWithoutRoom_SendsNothing()
        {
            await CreateRoomWithPlayersAsync();

            await _env.HubFor(Outsider).OnDisconnectedAsync(null);

            Assert.Empty(_env.AllDeliveries);
        }

        [Fact]
        public async Task OnDisconnected_OfReplacedConnection_KeepsNewConnectionOnline()
        {
            // The client reconnected before the server noticed the old connection dropped
            var (roomId, _, blackToken) = await CreateRoomWithPlayersAsync();
            Assert.NotNull(await _env.HubFor("conn-black-2").JoinRoom(roomId, blackToken));
            _env.ForgetDeliveries();

            await _env.HubFor(Black).OnDisconnectedAsync(null);

            Assert.Empty(_env.AllDeliveries);
            Assert.True(Info(roomId).BlackOnline);
        }

        [Fact]
        public async Task OnDisconnected_OfReplacedConnection_DoesNotStartRoomDeletion()
        {
            var (roomId, _, blackToken) = await CreateRoomWithPlayersAsync();
            Assert.NotNull(await _env.HubFor("conn-black-2").JoinRoom(roomId, blackToken));
            await _env.HubFor(White).OnDisconnectedAsync(null);

            // Black's old connection closed, but Black is online through the new one
            await _env.HubFor(Black).OnDisconnectedAsync(null);

            _time.Advance(TimeSpan.FromHours(1));
            Sweep();

            Assert.True(RoomExists(roomId));
        }

        #endregion
    }
}
