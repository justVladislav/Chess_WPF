
namespace Chess.Core.Models
{
    public struct CastlingRights
    {
        public bool IsWhiteKingMoved { get; set; }
        public bool IsBlackKingMoved { get; set; }
        public bool IsBlackLeftRookMoved { get; set; }
        public bool IsBlackRightRookMoved { get; set; }
        public bool IsWhiteLeftRookMoved { get; set; }
        public bool IsWhiteRightRookMoved { get; set; } 
    }
    public class ChessBoardState 
    {
        public ChessPiece?[,] Squares { get; } = new ChessPiece?[8, 8];
        public List<ChessMoveRecord> MoveHistory { get; } = new();

        // Everyone reads the game state; only the core (ChessGame and its rules) changes it.
        // internal is also visible to tests, which set up their own positions.
        internal Dictionary<PieceColor, Position> KingPositions { get; } = new();
        public Position? EnPassantTarget { get; internal set; }
        public bool IsWhiteTurn { get; internal set; } = true;
        internal CastlingRights Castling;   // a field, not a property: the rules change the flags in place

        private static readonly PieceType[] BackRank =
{
            PieceType.Rook,
            PieceType.Knight,
            PieceType.Bishop,
            PieceType.Queen,
            PieceType.King,
            PieceType.Bishop,
            PieceType.Knight,
            PieceType.Rook
        };

        public ChessBoardState()
        {
            
        }

        private static PieceType? GetInitialPieceType(int row, int col)
        {
            return row switch
            {
                0 or 7 => BackRank[col],
                1 or 6 => PieceType.Pawn,
                _ => null
            };
        }

        private static ChessPiece? CreateInitialPiece(int row, int col)
        {
            PieceType? type = GetInitialPieceType(row, col);

            if (type is null)
                return null;

            PieceColor color = row <= 1
                ? PieceColor.Black
                : PieceColor.White;

            return new ChessPiece
            {
                Type = type.Value,
                Color = color
            };
        }
        public void SetupInitialPosition()
        {
            for (int row = 0; row < 8; row++)
            {
                for (int col = 0; col < 8; col++)
                {
                    bool isDark = (row + col) % 2 != 0;

                    Squares[row, col] = CreateInitialPiece(row, col);
                    UpdateKingPosition(Squares[row, col], new Position(row, col));
                }
            }
        }
        public void ApplyNormalMoveUnchecked(Position from, Position to, PieceType? promotion = null)
        {
            if (Squares[from.Row, from.Column] is not ChessPiece movingPiece)
                return;

            bool isEnPassant =
                movingPiece.Type == PieceType.Pawn &&
                EnPassantTarget == to &&
                Squares[to.Row, to.Column] is null &&
                Math.Abs(to.Column - from.Column) == 1 &&
                to.Row - from.Row ==
                    (movingPiece.Color == PieceColor.White ? -1 : 1) &&
                Squares[from.Row, to.Column] is ChessPiece victim &&
                victim.Type == PieceType.Pawn &&
                victim.Color != movingPiece.Color;

            PieceType ? capturedPieceType;

            // The move kind is only needed for the history record
            MoveKind kind = MoveKind.Normal;

            if (isEnPassant)
            {
                kind = MoveKind.EnPassant;
                capturedPieceType = Squares[from.Row, to.Column]?.Type;
                Squares[from.Row, to.Column] = null;
            }
            else
            {
                capturedPieceType = Squares[to.Row, to.Column]?.Type;
            }

            if (promotion is not null)
                kind = MoveKind.Promotion;

            // The history keeps it as a pawn move; the chosen piece goes to PromotedTo
            AddMoveRecord(from,
                            to,
                            movingPiece.Type,
                            movingPiece.Color,
                            capturedPieceType,
                            kind,
                            promotion);

            // The chosen piece is what lands on the board
            if (promotion is PieceType promotedType)
            {
                movingPiece = new ChessPiece
                {
                    Color = movingPiece.Color,
                    Type = promotedType
                };
            }

            Squares[to.Row, to.Column] = movingPiece;
            Squares[from.Row, from.Column] = null;

            UpdateKingPosition(movingPiece, to);

            // En passant right for the next move
            UpdateEnPassantTarget(movingPiece, from, to);
        }        

        private void UpdateEnPassantTarget(
            ChessPiece movingPiece,
            Position from,
            Position to)
        {
            // Any move cancels the previous en passant right
            EnPassantTarget = null;

            if (movingPiece.Type != PieceType.Pawn)
                return;

            if (from.Column != to.Column)
                return;

            bool doubleMove = movingPiece.Color == PieceColor.White
                ? from.Row == 6 && to.Row == 4
                : from.Row == 1 && to.Row == 3;

            if (doubleMove)
            {
                EnPassantTarget = new Position(
                    (from.Row + to.Row) / 2,
                    from.Column);
            }
        }

        public void AddMoveRecord(Position from,
                                  Position to,
                                  PieceType piece,
                                  PieceColor color,
                                  PieceType? capturedPiece,
                                  MoveKind kind,
                                  PieceType? promotedTo = null)
        {

            var record = new ChessMoveRecord(
                from,
                to,
                piece,
                color,
                capturedPiece,
                kind,
                promotedTo);

            MoveHistory.Add(record);

        }

        private void UpdateKingPosition(ChessPiece? piece, Position to)
        {
            if (piece is null || piece is not { Type: PieceType.King } king)
                return;

            KingPositions[king.Color] = to;
        }
    }
}
