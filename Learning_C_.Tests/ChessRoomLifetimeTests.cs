using Chess.Core.AppConstants;
using Chess.Core.Models;
using Chess.Server;
using Learning_C_.Tests.Support;

namespace Learning_C_.Tests
{
    // A4 из remain_to_do, уровень комнаты: когда комнату можно удалить.
    // Пустое лобби живёт LobbyGrace, комната с начатой партией — GameGrace,
    // отсчёт идёт с момента, когда комнату покинул последний игрок.
    // Время идёт по ManualTimeProvider, ждать не нужно.
    public class ChessRoomLifetimeTests
    {
        private const string White = "client-white";
        private const string Black = "client-black";
        private const string Third = "client-third";
        private const string RoomId = "TESTROOM";

        private static readonly TimeSpan OneSecond = TimeSpan.FromSeconds(1);

        private readonly ManualTimeProvider _time = new();

        // Отключение так же, как его делает ChessHub.OnDisconnectedAsync
        private static void Leave(ChessRoom room, string connectionId)
        {
            Assert.True(room.MarkDisconnected(connectionId));
            room.CheckPlayersOnline();
        }

        private ChessRoom CreateRoom(out string whiteToken, out string blackToken)
        {
            var room = new ChessRoom(_time);

            whiteToken = room.TryJoin(White, null, out _)!.RejoinToken;
            blackToken = room.TryJoin(Black, null, out _)!.RejoinToken;
            Assert.True(room.TryConfigureTime(White, GameMode.Blitz, 3, 0));

            return room;
        }

        // ---------- лобби ----------

        [Fact]
        public void NewRoom_NobodyJoined_IsKeptDuringLobbyGrace()
        {
            var room = new ChessRoom(_time);

            _time.Advance(ChessRoom.LobbyGrace - OneSecond);

            Assert.False(room.TryReleaseAbandonedRoom());
        }

        [Fact]
        public void NewRoom_NobodyJoined_IsReleasedAfterLobbyGrace()
        {
            // CreateRoom без JoinRoom: такую комнату тоже надо убрать,
            // иначе вызовы CreateRoom в цикле заполнят память сервера
            var room = new ChessRoom(_time);

            _time.Advance(ChessRoom.LobbyGrace);

            Assert.True(room.TryReleaseAbandonedRoom());
        }

        [Fact]
        public void Lobby_HostOnline_IsNeverReleased()
        {
            var room = new ChessRoom(_time);
            Assert.NotNull(room.TryJoin(White, null, out _));

            _time.Advance(TimeSpan.FromHours(1));

            Assert.False(room.TryReleaseAbandonedRoom());
        }

        [Fact]
        public void Lobby_BothLeft_GraceCountsFromLastDisconnect()
        {
            var room = CreateRoom(out _, out _);

            // Игроки посидели в лобби дольше LobbyGrace: время создания комнаты не в счёт
            _time.Advance(TimeSpan.FromSeconds(80));
            Leave(room, White);
            _time.Advance(TimeSpan.FromSeconds(20));
            Leave(room, Black);

            _time.Advance(ChessRoom.LobbyGrace - OneSecond);
            Assert.False(room.TryReleaseAbandonedRoom());

            _time.Advance(OneSecond);
            Assert.True(room.TryReleaseAbandonedRoom());
        }

        [Fact]
        public void Lobby_OnlyOnePlayerLeft_IsNotReleased()
        {
            var room = CreateRoom(out _, out _);

            Leave(room, White);
            _time.Advance(TimeSpan.FromHours(1));

            Assert.False(room.TryReleaseAbandonedRoom());
        }

        [Fact]
        public void Lobby_PlayerReturnedByToken_RoomIsKept()
        {
            var room = CreateRoom(out string whiteToken, out _);
            Leave(room, White);
            Leave(room, Black);

            _time.Advance(ChessRoom.LobbyGrace - OneSecond);
            Assert.NotNull(room.TryJoin("client-white-2", whiteToken, out _));

            _time.Advance(TimeSpan.FromHours(1));
            Assert.False(room.TryReleaseAbandonedRoom());
        }

        // ---------- комната с начатой партией ----------

        [Theory]
        [InlineData(GamePhase.Playing)]
        [InlineData(GamePhase.Finished)]
        public void BothLeftAfterStart_RoomIsKeptForGameGrace(GamePhase phase)
        {
            var room = CreateRoom(out _, out _);
            Assert.NotNull(room.TryStartGame(White, RoomId));

            if (phase == GamePhase.Finished)
                Assert.NotNull(room.TryResign(Black));

            Leave(room, White);
            Leave(room, Black);

            // Времени лобби мало: у игроков есть токены, они могут вернуться к партии
            _time.Advance(ChessRoom.LobbyGrace);
            Assert.False(room.TryReleaseAbandonedRoom());

            _time.Advance(ChessRoom.GameGrace - ChessRoom.LobbyGrace - OneSecond);
            Assert.False(room.TryReleaseAbandonedRoom());

            _time.Advance(OneSecond);
            Assert.True(room.TryReleaseAbandonedRoom());
        }

        [Fact]
        public void Playing_OnePlayerOnline_IsNeverReleased()
        {
            var room = CreateRoom(out _, out _);
            Assert.NotNull(room.TryStartGame(White, RoomId));

            Leave(room, Black);
            _time.Advance(TimeSpan.FromHours(1));

            Assert.False(room.TryReleaseAbandonedRoom());
        }

        [Fact]
        public void Finished_PlayerReturnedByToken_RoomIsKept()
        {
            var room = CreateRoom(out _, out string blackToken);
            Assert.NotNull(room.TryStartGame(White, RoomId));
            Assert.NotNull(room.TryResign(White));
            Leave(room, White);
            Leave(room, Black);

            _time.Advance(ChessRoom.GameGrace - OneSecond);
            RoomJoinResult? back = room.TryJoin("client-black-2", blackToken, out _);
            Assert.NotNull(back);
            Assert.True(back.Resumed);

            _time.Advance(TimeSpan.FromHours(1));
            Assert.False(room.TryReleaseAbandonedRoom());
        }

        // ---------- закрытая комната ----------

        [Fact]
        public void ReleasedRoom_RejectsNewPlayersAndRejoinTokens()
        {
            // Гонка: ClockWatcher уже решил удалить комнату, а хаб успел её найти.
            // Войти в закрытую комнату нельзя ни новому игроку, ни по токену.
            var room = CreateRoom(out string whiteToken, out string blackToken);
            Leave(room, White);
            Leave(room, Black);
            _time.Advance(ChessRoom.LobbyGrace);

            Assert.True(room.TryReleaseAbandonedRoom());

            Assert.Null(room.TryJoin(Third, null, out _));
            Assert.Null(room.TryJoin("client-white-2", whiteToken, out _));
            Assert.Null(room.TryJoin("client-black-2", blackToken, out _));
        }

        [Fact]
        public void ReleasedEmptyRoom_RejectsFirstPlayer()
        {
            var room = new ChessRoom(_time);
            _time.Advance(ChessRoom.LobbyGrace);
            Assert.True(room.TryReleaseAbandonedRoom());

            Assert.Null(room.TryJoin(White, null, out _));
        }
    }
}
