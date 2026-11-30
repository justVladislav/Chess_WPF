using Chess.Core.Models;
using Chess.Server;

namespace Chess.Tests
{
    // The first game and a rematch must start the same way:
    // a clean board, new clocks, the next game number.
    public class ChessRoomStartTests
    {
        private const string White = "client-white";
        private const string Black = "client-black";
        private const string RoomId = "TESTROOM";

        private static readonly Position E2 = new(6, 4);
        private static readonly Position E4 = new(4, 4);
        private static readonly Position D2 = new(6, 3);
        private static readonly Position D4 = new(4, 3);

        private static ChessRoom CreateReadyRoom()
        {
            var room = new ChessRoom();

            Assert.NotNull(room.TryJoin(White, null, out _));
            Assert.NotNull(room.TryJoin(Black, null, out _));
            Assert.True(room.TryConfigureTime(White, GameMode.Blitz, 3, 0));

            return room;
        }

        private static void AssertFreshRunningGame(
            ChessRoom room,
            GameStartInfo? start,
            int expectedGameNumber)
        {
            Assert.NotNull(start);
            Assert.Equal(expectedGameNumber, start.GameNumber);

            Assert.Equal(RoomId, start.Room.RoomId);
            Assert.True(start.Room.IsStarted);

            Assert.True(start.Clock.IsRunning);
            Assert.Equal(PieceColor.White, start.Clock.ActivePlayer);
            Assert.InRange(start.Clock.WhiteMilliseconds, 179_000, 180_000);
            Assert.InRange(start.Clock.BlackMilliseconds, 179_000, 180_000);

            Assert.Empty(room.Game.Board.MoveHistory);
        }

        [Fact]
        public void TryStartGame_FirstGame_StartsFreshGameNumberOne()
        {
            var room = CreateReadyRoom();

            GameStartInfo? start = room.TryStartGame(White, RoomId);

            AssertFreshRunningGame(room, start, expectedGameNumber: 1);

            AppliedMove? move = room.TryMakeMove(White, E2, E4);
            Assert.NotNull(move);


        }

        [Fact]
        public void TryStartGame_RejectsGuestAndSecondStart()
        {
            var room = CreateReadyRoom();

            // Only the host (White) can start
            Assert.Null(room.TryStartGame(Black, RoomId));

            Assert.NotNull(room.TryStartGame(White, RoomId));

            // A running game cannot be started again
            Assert.Null(room.TryStartGame(White, RoomId));
        }

        [Fact]
        public void TryAcceptRematch_StartsNextGameTheSameWay()
        {
            var room = CreateReadyRoom();

            Assert.NotNull(room.TryStartGame(White, RoomId));
            AppliedMove? move = room.TryMakeMove(White, E2, E4);
            Assert.NotNull(move);
            Assert.NotNull(room.TryResign(Black));

            // Black offers, White accepts
            Assert.Equal(White, room.TryOfferRematch(Black, RoomId, out _));
            GameStartInfo? rematch = room.TryAcceptRematch(White, RoomId);

            AssertFreshRunningGame(room, rematch, expectedGameNumber: 2);

            // A move is accepted right away, without a separate start command
            move = room.TryMakeMove(White, D2, D4);
            Assert.NotNull(move);
        }

        [Fact]
        public void TryAcceptRematch_RejectsOfferingPlayerAndMissingOffer()
        {
            var room = CreateReadyRoom();

            Assert.NotNull(room.TryStartGame(White, RoomId));
            Assert.NotNull(room.TryResign(Black));

            // Nobody offered a rematch
            Assert.Null(room.TryAcceptRematch(White, RoomId));

            Assert.Equal(White, room.TryOfferRematch(Black, RoomId, out _));

            // The offerer cannot accept their own offer
            Assert.Null(room.TryAcceptRematch(Black, RoomId));
        }
    }
}
