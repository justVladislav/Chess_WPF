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
            Assert.Null(room.TryMakeMove(outsiderId, e2, e4));

            // Чёрные не могут ходить первыми
            Assert.Null(room.TryMakeMove(blackId, e7, e5));

            // Белые выполняют допустимый ход
            AppliedMove? whiteMove = room.TryMakeMove(whiteId, e2, e4);
            Assert.NotNull(whiteMove);
            Assert.Equal(1, whiteMove.GameNumber);
            Assert.Equal(1, whiteMove.Ply);
            Assert.Equal(e2, whiteMove.From);
            Assert.Equal(e4, whiteMove.To);
            Assert.Null(whiteMove.Result);
            // После хода белых часы идут у чёрных
            Assert.Equal(PieceColor.Black, whiteMove.Clock.ActivePlayer);

            // Белые не могут ходить дважды подряд
            Assert.Null(room.TryMakeMove(whiteId,
                new Position(6, 3), new Position(4, 3)));

            // Теперь ход чёрных
            AppliedMove? blackMove = room.TryMakeMove(blackId, e7, e5);
            Assert.NotNull(blackMove);
            Assert.Equal(2, blackMove.Ply);
            Assert.Equal(PieceColor.White, blackMove.Clock.ActivePlayer);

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
            Assert.NotNull(room.TryMakeMove("w", new Position(6, 4), new Position(4, 4)));
            Assert.NotNull(room.TryResign("b"));

            Assert.Equal("w", room.TryOfferRematch("b", "ROOM", out _));
            GameStartInfo? start = room.TryAcceptRematch("w", "ROOM");

            Assert.NotNull(start);
            Assert.Equal(2, start.GameNumber);
            Assert.True(start.Room.IsStarted);
            Assert.Empty(room.Game.Board.MoveHistory);
            // Ход принимается сразу, без отдельной команды StartRematch.
            AppliedMove? move = room.TryMakeMove("w", new Position(6, 3), new Position(4, 3));
            Assert.NotNull(move);
            // Нумерация полуходов в новой партии начинается заново
            Assert.Equal(2, move.GameNumber);
            Assert.Equal(1, move.Ply);
        }


        [Fact]
        public void OfferDraw_AcceptDrawn_MoveWhenGameFinisehd()
        {
            var room = new ChessRoom();
            room.TryJoin("w", null, out _);
            room.TryJoin("b", null, out _);
            room.TryConfigureTime("w", GameMode.Blitz, 3, 0);
            Assert.NotNull(room.TryStartGame("w", "ROOM"));
            Assert.NotNull(room.TryMakeMove("w", new Position(6, 4), new Position(4, 4)));
            Assert.NotNull(room.TryOfferDraw("b"));
            GameResult? draw = room.TryAcceptDraw("w");
            Assert.NotNull(draw);
            Assert.Equal(new GameResult(null, GameEndReason.DrawAgreement), draw);

            // В завершённой партии ходить нельзя — даже тому, чья очередь
            Assert.Null(room.TryMakeMove("b", new Position(1, 4), new Position(3, 4)));
            Assert.Null(room.TryMakeMove("w", new Position(6, 3), new Position(4, 3)));
        }
    }
}
