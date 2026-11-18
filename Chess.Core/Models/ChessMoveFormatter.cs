

namespace Chess.Core.Models
{
    public static class ChessMoveFormatter
    {

        public static string ToSquare(Position pos)
        {
            char file = (char)('a' + pos.Column);
            int rank = 8 - pos.Row;

            return $"{file}{rank}";
        }
        private static char PieceToChar(PieceType type, PieceColor color)
        {
            char symbol = type switch
            {
                PieceType.Pawn => 'P',
                PieceType.Rook => 'R',
                PieceType.Knight => 'N',
                PieceType.Bishop => 'B',
                PieceType.Queen => 'Q',
                PieceType.King => 'K',
                _ => throw new ArgumentOutOfRangeException(nameof(type))
            };

            return color == PieceColor.White
                ? symbol
                : char.ToLowerInvariant(symbol);
        }

        public static string Format(ChessMoveRecord move)
        {
            if (move.Kind == MoveKind.KingSideCastle)
                return "O-O";

            if (move.Kind == MoveKind.QueenSideCastle)
                return "O-O-O";

            char piece = PieceToChar(move.Piece, move.Color);

            string from = ToSquare(move.From);
            string to = ToSquare(move.To);

            // Превращение дописывается в конце, как в обычной нотации: e7->e8=Q
            string promotion = move.PromotedTo is PieceType promoted
                ? $"={PieceToChar(promoted, move.Color)}"
                : "";

            if (move.CapturedPiece is PieceType captured)
            {
                PieceColor enemy = move.Color == PieceColor.White
                    ? PieceColor.Black
                    : PieceColor.White;

                char victim = PieceToChar(captured, enemy);

                return $"{piece}{from}X{victim}{to}{promotion}";
            }

            return $"{piece}{from}->{to}{promotion}";
        }
    }
}
