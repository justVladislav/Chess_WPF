using Chess.Core.Models;
using Chess.Server;
using Chess.Core.AppConstants;

namespace Learning_C_.Tests
{
    public class ChessRoomTests
    {
        [Fact]
        public void TryMakeMove_ShouldValidatePlayerAndTurn()
        {
            // Arrange
            var room = new ChessRoom();

            string whiteId = "client-white";
            string blackId = "client-black";
            string outsiderId = "client-unknown";
            string roomId = "ABCDE";

            Assert.NotNull(room.TryJoin(whiteId, null, out _));
            Assert.NotNull(room.TryJoin(blackId, null, out _));
            Assert.True(room.TryConfigureTime(whiteId, GameMode.Blitz, 3, 0));
            Assert.NotNull(room.TryStartGame(whiteId, roomId));


            Position e2 = new(6, 4);
            Position e4 = new(4, 4);
            Position e7 = new(1, 4);
            Position e5 = new(3, 4);

            // Act & Assert

            // Посторонний не может выполнить ход
            Assert.False(room.TryMakeMove(outsiderId, e2, e4));

            // Чёрные не могут ходить первыми
            Assert.False(room.TryMakeMove(blackId, e7, e5));

            // Белые выполняют допустимый ход
            Assert.True(room.TryMakeMove(whiteId, e2, e4));

            // Белые не могут ходить дважды подряд
            Assert.False(room.TryMakeMove(whiteId,
                new Position(6, 3), new Position(4, 3)));

            // Теперь ход чёрных
            Assert.True(room.TryMakeMove(blackId, e7, e5));

            // Проверяем состояние партии
            Assert.Equal(2, room.Game.Board.MoveHistory.Count);
        }

        [Fact]
        public void AcceptRematch_StartsNewGameAtOnce()
        {
            var room = new ChessRoom();
            room.TryJoin("w", null, out _);
            room.TryJoin("b", null, out _);
            room.TryConfigureTime("w", GameMode.Blitz, 3, 0);
            Assert.NotNull(room.TryStartGame("w", "ROOM"));
            Assert.True(room.TryMakeMove("w", new Position(6, 4), new Position(4, 4)));
            Assert.NotNull(room.TryResign("b"));

            Assert.Equal("w", room.TryOfferRematch("b"));
            GameStartInfo? start = room.TryAcceptRematch("w", "ROOM");

            Assert.NotNull(start);
            Assert.Equal(2, start.GameNumber);
            Assert.True(start.Room.IsStarted);
            Assert.Empty(room.Game.Board.MoveHistory);
            // Ход принимается сразу, без отдельной команды StartRematch.
            Assert.True(room.TryMakeMove("w", new Position(6, 3), new Position(4, 3)));
        }

    }
}
