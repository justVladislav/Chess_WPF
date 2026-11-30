using Chess.Core.Models;
using Chess.Server;

namespace Chess.Tests
{
    // "New game" online: after a game the room returns to the lobby
    // when both agree, and the host picks the time again.
    public class ChessRoomNewGameTests
    {
        private const string White = "client-white";
        private const string Black = "client-black";
        private const string Third = "client-third";
        private const string RoomId = "TESTROOM";

        private static ChessRoom CreateFinishedRoom()
        {
            var room = new ChessRoom();

            Assert.NotNull(room.TryJoin(White, null, out _));
            Assert.NotNull(room.TryJoin(Black, null, out _));
            Assert.True(room.TryConfigureTime(White, GameMode.Blitz, 3, 0));
            Assert.NotNull(room.TryStartGame(White, RoomId));
            Assert.NotNull(room.TryResign(Black));

            return room;
        }

        [Fact]
        public void AcceptedNewGame_ReturnsToLobby_HostChoosesNewTimeAndStartsGameTwo()
        {
            var room = CreateFinishedRoom();

            Assert.Equal(White, room.TryOfferNewGame(Black));
            Assert.True(room.TryAcceptNewGame(White));

            ChessRoomInfo info = room.GetInfo(RoomId);
            Assert.Null(info.TimeControl);
            Assert.False(info.IsStarted);

            Assert.True(room.TryConfigureTime(White, GameMode.Rapid, 10, 5));
            GameStartInfo? start = room.TryStartGame(White, RoomId);

            Assert.NotNull(start);
            Assert.Equal(2, start.GameNumber);
            Assert.Equal(10, start.Room.TimeControl!.Minutes);
        }

        [Fact]
        public void OnlyOpponentCanAnswerOffer()
        {
            var room = CreateFinishedRoom();
            Assert.NotNull(room.TryOfferNewGame(White));

            // Cannot answer oneself, and neither can an outsider
            Assert.False(room.TryAcceptNewGame(White));
            Assert.Null(room.TryDeclineNewGame(White));
            Assert.False(room.TryAcceptNewGame(Third));
            Assert.Null(room.TryDeclineNewGame(Third));

            // A second offer is not accepted while the first one is pending
            Assert.Null(room.TryOfferNewGame(White));
            Assert.Null(room.TryOfferNewGame(Black));
        }

        [Fact]
        public void DeclinedNewGame_KeepsFinished_AndCanBeOfferedAgain()
        {
            var room = CreateFinishedRoom();
            Assert.NotNull(room.TryOfferNewGame(White));

            Assert.Equal(White, room.TryDeclineNewGame(Black));

            Assert.False(room.TryAcceptNewGame(Black));
            Assert.Equal(Black, room.TryOfferNewGame(White));
        }

        [Fact]
        public void OfferLeftOverFromPreviousGame_DoesNotBlockNextOffer()
        {
            // White offered a new game but a rematch was played:
            // the old offer must not survive the game start
            var room = CreateFinishedRoom();
            Assert.NotNull(room.TryOfferNewGame(White));
            Assert.NotNull(room.TryOfferRematch(White, RoomId, out _));
            Assert.Null(room.TryOfferRematch(Black, RoomId, out GameStartInfo? start));
            Assert.NotNull(start);

            // An offer from the previous game cannot be accepted
            Assert.NotNull(room.TryResign(Black));
            Assert.False(room.TryAcceptNewGame(Black));

            Assert.Equal(Black, room.TryOfferNewGame(White));
        }
    }
}
