
namespace Chess.Core.Models
{    

    public enum GameEndReason { Checkmate, Stalemate, Resignation, DrawAgreement, Timeout }  
    public enum GameStatus { InProgress, Check, Checkmate, Stalemate }

    public sealed record GameResult(PieceColor? Winner, GameEndReason Reason)
    {
        public bool IsDraw => Winner is null;
    }


    public sealed class ChessGame
    {   
        public ChessBoardState Board { get; }

        // Внутренние части ядра. Снаружи правила спрашивают через методы ниже,
        // чтобы клиент и сервер не повторяли их у себя.
        private ChessMoveService MoveService { get; }
        private ChessAttackMap AttackMap { get; }
        private ChessRules Rules { get; }

        // Чей сейчас ход
        public PieceColor SideToMove =>
            Board.IsWhiteTurn ? PieceColor.White : PieceColor.Black;

        // Стоит ли король этого цвета под боем
        public bool IsInCheck(PieceColor color) =>
            AttackMap.IsAttacked(
                Board._kingPositions[color],
                color == PieceColor.White ? PieceColor.Black : PieceColor.White);

        // Куда может пойти фигура с клетки from — для подсветки ходов
        public IReadOnlyList<PosAndIsAttackedCell>? GetLegalMoves(Position from) =>
            MoveService.GetLegalMoves(from, Board);

        public ChessGame()
        {
            Board = new ChessBoardState();
            Board.SetupInitialPosition();

            MoveService = new ChessMoveService();
            AttackMap = new ChessAttackMap(Board.Squares);
            Rules = new ChessRules(AttackMap);
        }

        public bool TryNormalMove(Position from, Position to, PieceType? promotion = null)
        {
            if (Board.Squares[from.Row, from.Column]
                is not ChessPiece movingPiece)
                return false;

            if (!Rules.MayPieceMove(movingPiece, Board))
                return false;

            var legalMoves = MoveService.GetLegalMoves(from, Board);

            if (legalMoves is null ||
                !legalMoves.Any(m => m.pos == to))
                return false;

            bool needsPromotion = IsPromotionMove(movingPiece, to);

            if (needsPromotion != promotion.HasValue)
                return false;

            if (promotion is not (null or PieceType.Queen or PieceType.Rook
                                  or PieceType.Bishop or PieceType.Knight))
                return false;

            // Ход проверен, теперь применяем его
            Rules.RegisterCapturedRook(
                Board.Squares[to.Row, to.Column], to, Board);

            Board.currentMoveKind = MoveKind.Normal;
            Board.ApplyNormalMoveUnchecked(from, to, promotion);

            Rules.UpdateWhoHasMove(Board);
            Rules.UpdateCastleMoveVariables(from, Board);
            AttackMap.FillTheMaps(Board.Squares);

            return true;
        }

        public bool TryCastle(Position from, Position to)
        {
            if (Board.Squares[from.Row, from.Column]
                is not { Type: PieceType.King } king)
                return false;

            if (!Rules.MayPieceMove(king, Board))
                return false;

            if (!Rules.ProceedCastling(Board, from, to))
                return false;

            var kind = to.Column == 6
                ? MoveKind.KingSideCastle
                : MoveKind.QueenSideCastle;

            Board.AddMoveRecord(
                from, to,
                king.Type,
                king.Color,
                null,
                kind);

            Board.EnPassantTarget = null;
            AttackMap.FillTheMaps(Board.Squares);

            return true;
        }

        public bool TryMove(Position from, Position to, PieceType? promotion = null)
        {
            if (from.Row is < 0 or > 7 ||
                from.Column is < 0 or > 7 ||
                to.Row is < 0 or > 7 ||
                to.Column is < 0 or > 7)
                return false;

            if (Board.Squares[from.Row, from.Column]
                is not ChessPiece piece)
                return false;

            if (!Rules.MayPieceMove(piece, Board))
                return false;

            bool isCastling =
                piece.Type == PieceType.King &&
                from.Column == 4 &&
                from.Row == to.Row &&
                Math.Abs(to.Column - from.Column) == 2;

            return isCastling
                ? TryCastle(from, to)
                : TryNormalMove(from, to, promotion);
        }

        public GameStatus GetStatus()
        {
            PieceColor side = SideToMove;

            bool inCheck = IsInCheck(side);
            bool hasMoves = AttackMap.HasAnyLegalMove(side, Board);

            return (inCheck, hasMoves) switch
            {
                (true, false) => GameStatus.Checkmate,
                (false, false) => GameStatus.Stalemate,
                (true, true) => GameStatus.Check,
                _ => GameStatus.InProgress
            };
        }

        public static bool IsPromotionMove(
        ChessPiece piece,
        Position target)
        {
            return piece.Type == PieceType.Pawn 
                && target.Row == (piece.Color 
                == PieceColor.White ? 0 : 7);
        }

    }
}
