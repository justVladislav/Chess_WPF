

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

            if (move.CapturedPiece is PieceType captured)
            {
                PieceColor enemy = move.Color == PieceColor.White
                    ? PieceColor.Black
                    : PieceColor.White;

                char victim = PieceToChar(captured, enemy);

                return $"{piece}{from}X{victim}{to}";
            }

            return $"{piece}{from}->{to}";
        }
    }
}
