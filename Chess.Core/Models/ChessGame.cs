using System.Text;

namespace Chess.Core.Models
{
    // Новые значения — только в конец: по сети enum уходит числом
    public enum GameEndReason
    {
        Checkmate, Stalemate, Resignation, DrawAgreement, Timeout,
        InsufficientMaterial, FiftyMoveRule, ThreefoldRepetition,
        TimeoutVsInsufficientMaterial      // флаг упал, но сопернику нечем поставить мат
    }

    public enum GameStatus
    {
        InProgress, Check, Checkmate, Stalemate,
        InsufficientMaterial, FiftyMoveRule, ThreefoldRepetition
    }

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

            RecordPosition();
        }

        // ---------------- ничьи по правилам (C1) ----------------

        // Полуходы подряд без взятия и без хода пешкой. 100 — это 50 ходов.
        public int HalfMoveClock { get; private set; }

        // Сколько раз встречалась каждая позиция с последнего необратимого хода
        private readonly Dictionary<string, int> _positionCounts = new();
        private int _currentPositionCount;

        // Вызывается после каждого принятого хода — и обычного, и рокировки
        private void AfterMove()
        {
            ChessMoveRecord last = Board.MoveHistory[^1];

            bool irreversible = last.Piece == PieceType.Pawn || last.CapturedPiece is not null;
            HalfMoveClock = irreversible ? 0 : HalfMoveClock + 1;

            // После взятия или хода пешкой прежние позиции уже не повторятся
            if (irreversible)
                _positionCounts.Clear();

            RecordPosition();
        }

        private void RecordPosition()
        {
            string key = PositionKey();
            _positionCounts.TryGetValue(key, out int count);
            _positionCounts[key] = _currentPositionCount = count + 1;
        }

        // Одна и та же позиция: те же фигуры на тех же клетках, тот же
        // чей ход, те же права на рокировку и то же возможное взятие на проходе.
        private string PositionKey()
        {
            var key = new StringBuilder(72);

            foreach (ChessPiece? piece in Board.Squares)
                key.Append(piece is null ? '.' : PieceChar(piece));

            key.Append(SideToMove == PieceColor.White ? 'w' : 'b');

            // Права на рокировку: 1 — король и ладья ещё не ходили
            CastlingRights c = Board.Castling;
            key.Append(c.IsWhiteKingMoved ? '0' : '1')
               .Append(c.IsWhiteLeftRookMoved ? '0' : '1')
               .Append(c.IsWhiteRightRookMoved ? '0' : '1')
               .Append(c.IsBlackKingMoved ? '0' : '1')
               .Append(c.IsBlackLeftRookMoved ? '0' : '1')
               .Append(c.IsBlackRightRookMoved ? '0' : '1');

            // Поле взятия на проходе меняет позицию, только если взять действительно можно
            if (Board.EnPassantTarget is Position ep && CanCaptureEnPassant(ep))
                key.Append(ep.Row).Append(ep.Column);

            return key.ToString();
        }

        private bool CanCaptureEnPassant(Position ep)
        {
            // Бьющая пешка стоит рядом с прыгнувшей: на соседней вертикали,
            // на одну строку позади поля взятия (белые бьют вверх, чёрные вниз)
            int row = SideToMove == PieceColor.White ? ep.Row + 1 : ep.Row - 1;

            return IsOwnPawn(row, ep.Column - 1) || IsOwnPawn(row, ep.Column + 1);
        }

        private bool IsOwnPawn(int row, int column) =>
            column is >= 0 and < 8 &&
            Board.Squares[row, column] is { Type: PieceType.Pawn } pawn &&
            pawn.Color == SideToMove;

        private static char PieceChar(ChessPiece piece)
        {
            char c = piece.Type switch
            {
                PieceType.Pawn => 'p',
                PieceType.Knight => 'n',
                PieceType.Bishop => 'b',
                PieceType.Rook => 'r',
                PieceType.Queen => 'q',
                _ => 'k'
            };

            return piece.Color == PieceColor.White ? char.ToUpperInvariant(c) : c;
        }

        private IEnumerable<(ChessPiece Piece, int Row, int Column)> PiecesOf(PieceColor color)
        {
            for (int row = 0; row < 8; row++)
                for (int column = 0; column < 8; column++)
                    if (Board.Squares[row, column] is ChessPiece piece &&
                        piece.Color == color &&
                        piece.Type != PieceType.King)
                        yield return (piece, row, column);
        }

        // Хватит ли этому цвету фигур, чтобы поставить мат голому королю:
        // пешка, ладья, ферзь или хотя бы две лёгкие фигуры
        public bool HasMatingMaterial(PieceColor color)
        {
            int minors = 0;

            foreach (var (piece, _, _) in PiecesOf(color))
            {
                if (piece.Type is PieceType.Pawn or PieceType.Rook or PieceType.Queen)
                    return true;

                minors++;
            }

            return minors >= 2;
        }

        // Мат невозможен ни при какой игре: K–K, K+лёгкая–K,
        // K+B–K+B со слонами одного цвета полей
        public bool IsInsufficientMaterial()
        {
            if (HasMatingMaterial(PieceColor.White) || HasMatingMaterial(PieceColor.Black))
                return false;

            // Здесь у каждой стороны не больше одной лёгкой фигуры
            var minors = PiecesOf(PieceColor.White).Concat(PiecesOf(PieceColor.Black)).ToList();

            if (minors.Count <= 1)
                return true;

            return minors.All(m => m.Piece.Type == PieceType.Bishop) &&
                   (minors[0].Row + minors[0].Column) % 2 == (minors[1].Row + minors[1].Column) % 2;
        }

        // Партия окончена этим ходом? Мат — победа сделавшего ход, остальное — ничьи.
        public GameResult? GetResult() => GetStatus() switch
        {
            GameStatus.Checkmate => new GameResult(Opposite(SideToMove), GameEndReason.Checkmate),
            GameStatus.Stalemate => new GameResult(null, GameEndReason.Stalemate),
            GameStatus.InsufficientMaterial => new GameResult(null, GameEndReason.InsufficientMaterial),
            GameStatus.FiftyMoveRule => new GameResult(null, GameEndReason.FiftyMoveRule),
            GameStatus.ThreefoldRepetition => new GameResult(null, GameEndReason.ThreefoldRepetition),
            _ => null
        };

        // Флаг упал (B2). По правилам FIDE это ничья, если у соперника
        // нет никакой возможности поставить мат.
        public GameResult TimeoutResult(PieceColor loser)
        {
            PieceColor winner = Opposite(loser);

            // Одной лёгкой фигурой мат возможен, только если у проигравшего
            // есть свои фигуры, которые заблокируют его короля
            bool winnerCanMate =
                HasMatingMaterial(winner) ||
                (PiecesOf(winner).Any() && PiecesOf(loser).Any());

            return winnerCanMate
                ? new GameResult(winner, GameEndReason.Timeout)
                : new GameResult(null, GameEndReason.TimeoutVsInsufficientMaterial);
        }

        private static PieceColor Opposite(PieceColor color) =>
            color == PieceColor.White ? PieceColor.Black : PieceColor.White;

        // TryNormalMove и TryCastle закрыты: генератор кладёт g1/c1 в ходы короля,
        // и TryNormalMove(e1, g1) переставил бы короля без ладьи. Снаружи — только TryMove.
        private bool TryNormalMove(Position from, Position to, PieceType? promotion = null)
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
            AfterMove();

            return true;
        }

        private bool TryCastle(Position from, Position to)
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
            AfterMove();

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

            // Мат важнее любой ничьей: мат последним из 50 ходов — всё равно мат
            if (!hasMoves)
                return inCheck ? GameStatus.Checkmate : GameStatus.Stalemate;

            if (IsInsufficientMaterial())
                return GameStatus.InsufficientMaterial;

            if (HalfMoveClock >= 100)
                return GameStatus.FiftyMoveRule;

            if (_currentPositionCount >= 3)
                return GameStatus.ThreefoldRepetition;

            return inCheck ? GameStatus.Check : GameStatus.InProgress;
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
