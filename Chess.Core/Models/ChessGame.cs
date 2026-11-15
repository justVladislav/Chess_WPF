
namespace Chess.Core.Models
{    

    public enum GameEndReason { Checkmate, Stalemate, Resignation, DrawAgreement, Timeout }

    public sealed record GameResult(PieceColor? Winner, GameEndReason Reason)
    {
        public bool IsDraw => Winner is null;
    }


    public sealed class ChessGame
    {   
        public ChessBoardState Board { get; }
        public ChessMoveService MoveService { get; }
        public ChessAttackMap AttackMap { get; }
        public ChessRules Rules { get; }

        public ChessGame()
        {
            Board = new ChessBoardState();
            Board.SetupInitialPosition();

            MoveService = new ChessMoveService();
            AttackMap = new ChessAttackMap(Board.Squares);
            Rules = new ChessRules(AttackMap);
        }

        public bool TryNormalMove(Position from, Position to)
        {
            if (Board.Squares[from.Row, from.Column]
                is not ChessPiece movingPiece)
                return false;

            if (!Rules.MayPieceMove(movingPiece))
                return false;

            var legalMoves = MoveService.GetLegalMoves(from, Board);

            if (legalMoves is null ||
                !legalMoves.Any(m => m.pos == to))
                return false;

            // Ход проверен, теперь применяем его
            Rules.RegisterCapturedRook(
                Board.Squares[to.Row, to.Column], to);

            Board.currentMoveKind = MoveKind.Normal;
            Board.ApplyNormalMoveUnchecked(from, to);

            Rules.UpdateWhoHasMove();
            Rules.UpdateCastleMoveVariables(from);

            if (movingPiece.Type == PieceType.King)
                Board._kingPositions[movingPiece.Color] = to;

            AttackMap.FillTheMaps(Board.Squares);

            return true;
        }

        public bool TryCastle(Position from, Position to)
        {
            if (Board.Squares[from.Row, from.Column]
                is not { Type: PieceType.King } king)
                return false;

            if (!Rules.MayPieceMove(king))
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

            Board._kingPositions[king.Color] = to;
            Board.EnPassantTarget = null;

            AttackMap.FillTheMaps(Board.Squares);

            return true;
        }

        public bool TryMove(Position from, Position to)
        {
            if (from.Row is < 0 or > 7 ||
                from.Column is < 0 or > 7 ||
                to.Row is < 0 or > 7 ||
                to.Column is < 0 or > 7)
                return false;

            if (Board.Squares[from.Row, from.Column]
                is not ChessPiece piece)
                return false;

            if (!Rules.MayPieceMove(piece))
                return false;

            bool isCastling =
                piece.Type == PieceType.King &&
                from.Column == 4 &&
                from.Row == to.Row &&
                Math.Abs(to.Column - from.Column) == 2;

            return isCastling
                ? TryCastle(from, to)
                : TryNormalMove(from, to);
        }

    }
}
