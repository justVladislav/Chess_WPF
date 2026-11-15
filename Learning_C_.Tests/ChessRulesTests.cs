using Chess.Core.Models;
using Learning_C_.Models;
namespace Learning_C_.Tests
{
    public class ChessRulesTests
    {

        [Fact]
        public void WhiteKing_ShortCastle()
        {

            var chessBoard = new ChessBoardState();
            var chessAttackMap = new ChessAttackMap(chessBoard.Squares);
            var chessRules = new ChessRules(chessAttackMap);

            chessBoard.Squares[7, 4] = new ChessPiece
            {
                Type = PieceType.King,
                Color = PieceColor.White
            };

            chessBoard.Squares[7, 7] = new ChessPiece
            {
                Type = PieceType.Rook,
                Color = PieceColor.White
            };

            bool CanCaslte = chessRules.ProceedCastling(chessBoard, new Position(7, 4), new Position(7, 6));

            Assert.True(CanCaslte);

            // Исходные позиции теперь пустые
            Assert.Null(chessBoard.Squares[7, 4]);
            Assert.Null(chessBoard.Squares[7, 7]);

            // Король переместился на g1
            Assert.Equal(
                PieceType.King,
                chessBoard.Squares[7, 6]?.Type);

            // Ладья переместилась на f1
            Assert.Equal(
                PieceType.Rook,
                chessBoard.Squares[7, 5]?.Type);

        }

        [Fact]
        public void BlackKing_LongCastle()
        {

            var chessBoard = new ChessBoardState();

            chessBoard.Squares[0, 4] = new ChessPiece
            {
                Type = PieceType.King,
                Color = PieceColor.Black
            };

            chessBoard.Squares[0, 0] = new ChessPiece
            {
                Type = PieceType.Rook,
                Color = PieceColor.Black
            };

            chessBoard.Squares[4, 2] = new ChessPiece
            {
                Type = PieceType.Rook,
                Color = PieceColor.White
            };
            var chessAttackMap = new ChessAttackMap(chessBoard.Squares);
            var chessRules = new ChessRules(chessAttackMap);

            chessRules.isWhiteTurn = !chessRules.isWhiteTurn;



            bool CanCaslte = chessRules.ProceedCastling(chessBoard, new Position(0, 4), new Position(0, 2));

            Assert.False(CanCaslte);

            // Исходные позиции теперь пустые
            Assert.Null(chessBoard.Squares[0, 2]);
            Assert.Null(chessBoard.Squares[0, 3]);

            // Король переместился на g1
            //Assert.Equal(
            //    PieceType.King,
            //    chessBoard.Squares[0, 2]?.Type);

            //// Ладья переместилась на f1
            //Assert.Equal(
            //    PieceType.Rook,
            //    chessBoard.Squares[0, 3]?.Type);

        }
    }
}
