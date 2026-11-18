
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
        public Dictionary<PieceColor, Position> _kingPositions = new();
        public List<ChessMoveRecord> MoveHistory { get; } = new();
        public MoveKind currentMoveKind { get; set; } = MoveKind.Normal;
        public Position? EnPassantTarget { get; set; }
        public bool IsWhiteTurn { get; set; } = true;
        public CastlingRights Castling;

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

            if (isEnPassant)
            {
                currentMoveKind = MoveKind.EnPassant;
                capturedPieceType = Squares[from.Row, to.Column]?.Type;
                Squares[from.Row, to.Column] = null;
            }
            else
            {
                capturedPieceType = Squares[to.Row, to.Column]?.Type;
            }

            if (promotion is not null)
                currentMoveKind = MoveKind.Promotion;

            // В истории ход остаётся ходом пешки, выбранная фигура — в PromotedTo
            AddMoveRecord(from,
                            to,
                            movingPiece.Type,
                            movingPiece.Color,
                            capturedPieceType,
                            currentMoveKind,
                            promotion);

            // На доску встаёт уже выбранная фигура
            if (promotion is PieceType promotedType)
            {
                movingPiece = new ChessPiece
                {
                    Color = movingPiece.Color,
                    Type = promotedType
                };
            }

            // Перемещаем нашу фигуру
            Squares[to.Row, to.Column] = movingPiece;
            Squares[from.Row, from.Column] = null;

            UpdateKingPosition(movingPiece, to);

            // Обновляем право взятия для следующего хода
            UpdateEnPassantTarget(movingPiece, from, to);
        }        

        private void UpdateEnPassantTarget(
            ChessPiece movingPiece,
            Position from,
            Position to)
        {
            // После любого хода предыдущее право исчезает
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

        public void UpdateCastleMoveKind(Position to)
        {

            if (to.Column == 6) currentMoveKind = MoveKind.KingSideCastle;
            else currentMoveKind = MoveKind.QueenSideCastle;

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

            _kingPositions[king.Color] = to;
        }
    }
}
