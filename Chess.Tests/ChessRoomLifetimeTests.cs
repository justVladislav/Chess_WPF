using Chess.Core.Models;
using Chess.Server;
using Chess.Tests.Support;

namespace Chess.Tests
{
    // Room level: when a room can be deleted.
    // An empty lobby lives LobbyGrace, a room with a started game GameGrace,
    // counted from the moment the last player left the room.
    // Time runs on ManualTimeProvider, no waiting.
    public class ChessRoomLifetimeTests
    {
        private const string White = "client-white";
        private const string Black = "client-black";
        private const string Third = "client-third";
        private const string RoomId = "TESTROOM";

        private static readonly TimeSpan OneSecond = TimeSpan.FromSeconds(1);

        private readonly ManualTimeProvider _time = new();

        // Disconnect the same way ChessHub.OnDisconnectedAsync does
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

        #region Lobby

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
            // CreateRoom without JoinRoom: such a room must be removed too,
            // otherwise CreateRoom calls in a loop would fill the server memory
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

            // The players sat in the lobby longer than LobbyGrace: the room creation time does not count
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

#endregion

        #region Room with a started game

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

            // Lobby time is too short: the players have tokens and can return to the game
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

#endregion

        #region Closed room

        [Fact]
        public void ReleasedRoom_RejectsNewPlayersAndRejoinTokens()
        {
            // Race: ClockWatcher already decided to delete the room, but the hub found it.
            // Nobody can enter a closed room, neither a new player nor with a token.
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

        #endregion
    }
}
