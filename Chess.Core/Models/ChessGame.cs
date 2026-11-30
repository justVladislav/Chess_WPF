using System.Text;

namespace Chess.Core.Models
{
    // Append new values only at the end: the enum goes over the network as a number
    public enum GameEndReason
    {
        Checkmate, Stalemate, Resignation, DrawAgreement, Timeout,
        InsufficientMaterial, FiftyMoveRule, ThreefoldRepetition,
        TimeoutVsInsufficientMaterial      // flag fell, but the opponent cannot possibly mate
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

        // Core internals. Callers ask about the rules through the methods below,
        // so the client and the server do not duplicate them.
        private ChessMoveService MoveService { get; }
        private ChessAttackMap AttackMap { get; }
        private ChessRules Rules { get; }

        public PieceColor SideToMove =>
            Board.IsWhiteTurn ? PieceColor.White : PieceColor.Black;

        // Is the king of this color in check
        public bool IsInCheck(PieceColor color) =>
            AttackMap.IsAttacked(
                Board.KingPositions[color],
                color == PieceColor.White ? PieceColor.Black : PieceColor.White);

        // Squares the piece on `from` can move to, for move highlighting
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

        #region Draws by rule

        // Consecutive half-moves without a capture or a pawn move. 100 means 50 moves.
        public int HalfMoveClock { get; private set; }

        // How many times each position occurred since the last irreversible move
        private readonly Dictionary<string, int> _positionCounts = new();
        private int _currentPositionCount;

        // Called after every accepted move, castling included
        private void AfterMove()
        {
            ChessMoveRecord last = Board.MoveHistory[^1];

            bool irreversible = last.Piece == PieceType.Pawn || last.CapturedPiece is not null;
            HalfMoveClock = irreversible ? 0 : HalfMoveClock + 1;

            // After a capture or a pawn move, earlier positions cannot repeat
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

        // The same position: same pieces on the same squares, same side to move,
        // same castling rights and the same possible en passant capture.
        private string PositionKey()
        {
            var key = new StringBuilder(72);

            foreach (ChessPiece? piece in Board.Squares)
                key.Append(piece is null ? '.' : PieceChar(piece));

            key.Append(SideToMove == PieceColor.White ? 'w' : 'b');

            // Castling rights: 1 means the king and the rook have not moved yet
            CastlingRights c = Board.Castling;
            key.Append(c.IsWhiteKingMoved ? '0' : '1')
               .Append(c.IsWhiteLeftRookMoved ? '0' : '1')
               .Append(c.IsWhiteRightRookMoved ? '0' : '1')
               .Append(c.IsBlackKingMoved ? '0' : '1')
               .Append(c.IsBlackLeftRookMoved ? '0' : '1')
               .Append(c.IsBlackRightRookMoved ? '0' : '1');

            // The en passant square changes the position only if the capture is actually possible
            if (Board.EnPassantTarget is Position ep && CanCaptureEnPassant(ep))
                key.Append(ep.Row).Append(ep.Column);

            return key.ToString();
        }

        private bool CanCaptureEnPassant(Position ep)
        {
            // The capturing pawn stands next to the pawn that jumped: on a neighbouring file,
            // one rank behind the en passant square (White captures upwards, Black downwards)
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

        // Does this color have enough material to mate a bare king:
        // a pawn, a rook, a queen or at least two minor pieces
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

        // Mate is impossible with any play: K–K, K+minor–K,
        // K+B–K+B with bishops on squares of the same color
        public bool IsInsufficientMaterial()
        {
            if (HasMatingMaterial(PieceColor.White) || HasMatingMaterial(PieceColor.Black))
                return false;

            // Here each side has at most one minor piece
            var minors = PiecesOf(PieceColor.White).Concat(PiecesOf(PieceColor.Black)).ToList();

            if (minors.Count <= 1)
                return true;

            return minors.All(m => m.Piece.Type == PieceType.Bishop) &&
                   (minors[0].Row + minors[0].Column) % 2 == (minors[1].Row + minors[1].Column) % 2;
        }

        #endregion

        // Is the game over after this move? Checkmate is a win for the side that moved; the rest are draws.
        public GameResult? GetResult() => GetStatus() switch
        {
            GameStatus.Checkmate => new GameResult(Opposite(SideToMove), GameEndReason.Checkmate),
            GameStatus.Stalemate => new GameResult(null, GameEndReason.Stalemate),
            GameStatus.InsufficientMaterial => new GameResult(null, GameEndReason.InsufficientMaterial),
            GameStatus.FiftyMoveRule => new GameResult(null, GameEndReason.FiftyMoveRule),
            GameStatus.ThreefoldRepetition => new GameResult(null, GameEndReason.ThreefoldRepetition),
            _ => null
        };

        // The flag fell. Under FIDE rules this is a draw if the opponent
        // has no way at all to checkmate.
        public GameResult TimeoutResult(PieceColor loser)
        {
            PieceColor winner = Opposite(loser);

            // With a single minor piece mate is only possible if the loser
            // has pieces of their own that can block their king
            bool winnerCanMate =
                HasMatingMaterial(winner) ||
                (PiecesOf(winner).Any() && PiecesOf(loser).Any());

            return winnerCanMate
                ? new GameResult(winner, GameEndReason.Timeout)
                : new GameResult(null, GameEndReason.TimeoutVsInsufficientMaterial);
        }

        private static PieceColor Opposite(PieceColor color) =>
            color == PieceColor.White ? PieceColor.Black : PieceColor.White;

        // TryNormalMove and TryCastle are private: the generator puts g1/c1 among the king's moves,
        // and TryNormalMove(e1, g1) would move the king without the rook. From outside, use TryMove only.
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

            Rules.RegisterCapturedRook(
                Board.Squares[to.Row, to.Column], to, Board);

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

            // Checkmate beats any draw: mate on the last of the 50 moves is still mate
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
