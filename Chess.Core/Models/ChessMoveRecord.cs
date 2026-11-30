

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
    int Ply,                 // half-move number in the game, starting at 1
    Position From,
    Position To,
    ClockSnapshot Clock,
    GameResult? Result,          // not null if this move ended the game
    PieceType? Promotion = null); // not null if a pawn was promoted

}
