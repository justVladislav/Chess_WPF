

namespace Chess.Core.Models
{

    public enum MoveKind
    {
        Normal,
        KingSideCastle,
        QueenSideCastle,
        EnPassant,
        Promotion
    }
    public record ChessMoveRecord(
        Position From,
        Position To,
        PieceType Piece,
        PieceColor Color,
        PieceType? CapturedPiece,
        MoveKind Kind
    );
}
