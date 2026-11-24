using Chess.Core.AppConstants;
using Chess.Core.Models;
using Chess.Server;

namespace Learning_C_.Tests
{
    // «Новая партия» онлайн: после партии комната по согласию обоих
    // возвращается в лобби, и хост заново выбирает время.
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

            // Сам себе не отвечает, посторонний — тоже
            Assert.False(room.TryAcceptNewGame(White));
            Assert.Null(room.TryDeclineNewGame(White));
            Assert.False(room.TryAcceptNewGame(Third));
            Assert.Null(room.TryDeclineNewGame(Third));

            // Повторное предложение, пока висит первое, не принимается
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
            // Белые предложили новую партию, но сыграли реванш:
            // старое предложение не должно пережить старт партии
            var room = CreateFinishedRoom();
            Assert.NotNull(room.TryOfferNewGame(White));
            Assert.NotNull(room.TryOfferRematch(White, RoomId, out _));
            Assert.Null(room.TryOfferRematch(Black, RoomId, out GameStartInfo? start));
            Assert.NotNull(start);

            // Принять предложение из прошлой партии нельзя
            Assert.NotNull(room.TryResign(Black));
            Assert.False(room.TryAcceptNewGame(Black));

            Assert.Equal(Black, room.TryOfferNewGame(White));
        }
    }
}
