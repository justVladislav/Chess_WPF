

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
        MoveKind Kind,
        PieceType? PromotedTo
    );

    public sealed record AppliedMove(
    int GameNumber,
    int Ply,                 // порядковый номер полухода в партии, с 1
    Position From,
    Position To,
    ClockSnapshot Clock,
    GameResult? Result,          // не null, если этим ходом партия закончилась
    PieceType? Promotion = null); // не null, если пешка превратилась

}
