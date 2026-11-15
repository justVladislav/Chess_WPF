
using Chess.Core.Models;

namespace Learning_C_.Tests;

public class ChessBoardStateTests
{
    [Fact]
    public void ApplyNormalMoveUnchecked_MovesPieceAndClearsSource()
    {
        // Arrange — подготовка
        var board = new ChessBoardState();

        var pawn = new ChessPiece
        {
            Type = PieceType.Pawn,
            Color = PieceColor.White
        };

        var from = new Position(6, 4);
        var to = new Position(4, 4);

        board.Squares[from.Row, from.Column] = pawn;

        // Act — выполняем действие
        board.ApplyNormalMoveUnchecked(from, to);

        // Assert — проверяем результат
        Assert.Null(board.Squares[from.Row, from.Column]);
        Assert.Same(pawn, board.Squares[to.Row, to.Column]);
    }


}