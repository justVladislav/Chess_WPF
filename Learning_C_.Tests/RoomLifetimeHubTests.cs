using Chess.Core.AppConstants;
using Chess.Core.Models;
using Chess.Server;
using Learning_C_.Tests.Support;

namespace Learning_C_.Tests
{
    // A4 из remain_to_do, уровень хаба и ChessRoomManager:
    // словарь «соединение → комната», отключение только из своей комнаты
    // и удаление брошенных комнат тем же обходом, что делает ClockWatcher.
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

        // Один проход ClockWatcher по комнатам: те же вызовы в том же порядке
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

        // ---------- удаление комнат ----------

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

            // Отметку времени ставит OnDisconnectedAsync, а не конструктор комнаты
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

        // ---------- одно соединение — одна комната ----------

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

            // Во второй комнате место не занято, в первой игрок на месте
            Assert.False(Info(second).HasWhite);
            Assert.True(Info(first).WhiteOnline);
        }

        // ---------- отключение ----------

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
            // Клиент переподключился раньше, чем сервер заметил обрыв старого соединения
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

            // Старое соединение чёрных закрылось, но чёрные в сети через новое
            await _env.HubFor(Black).OnDisconnectedAsync(null);

            _time.Advance(TimeSpan.FromHours(1));
            Sweep();

            Assert.True(RoomExists(roomId));
        }
    }
}
