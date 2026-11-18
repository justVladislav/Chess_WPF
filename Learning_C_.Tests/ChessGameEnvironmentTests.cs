using Chess.Core.AppConstants;
using Chess.Core.Models;
using Learning_C_.Tests.Support;
using Learning_C_.ViewModels;
 

namespace Learning_C_.Tests
{
    public class ChessGameEnvironmentTests
    {
        [Fact]
        public void NewGame_ShouldHaveInitialPosition()
        {
            var game = new ChessGame();

            Assert.Equal(32,
                game.Board.Squares.Cast<ChessPiece?>()
                    .Count(p => p is not null));

            Assert.Equal(PieceType.King,
                game.Board.Squares[7, 4]?.Type);

            Assert.Equal(PieceColor.White,
                game.Board.Squares[7, 4]?.Color);
        }

        [Fact]
        public void TryNormalMove_ValidPawnMove_ShouldUpdateBoard()
        {
            var game = new ChessGame();

            bool result = game.TryNormalMove(
                new Position(6, 4), // e2
                new Position(4, 4)); // e4

            Assert.True(result);

            Assert.Null(game.Board.Squares[6, 4]);

            Assert.Equal(
                PieceType.Pawn,
                game.Board.Squares[4, 4]?.Type);

            Assert.Single(game.Board.MoveHistory);
        }

    }
}
