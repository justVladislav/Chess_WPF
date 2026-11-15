
namespace Chess.Core.Models
{
    public enum PieceType
    {
        Pawn,
        Rook,
        Knight,
        Bishop,
        Queen,
        King
    }

    

    public enum PieceColor
    {
        White,
        Black
    }

    public class ChessPiece
    {
        public PieceType Type { get; init; }
        public PieceColor Color { get; init; }        
    }
}
