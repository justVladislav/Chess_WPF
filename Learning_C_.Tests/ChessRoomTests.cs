using Chess.Core.Models;
using Chess.Server;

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

            //Assert.Equal(PieceColor.White, room.TryJoin(whiteId));
            //Assert.Equal(PieceColor.Black, room.TryJoin(blackId));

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
    }
}
