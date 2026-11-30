

namespace Chess.Core.Models
{
    public class ChessRules
    {       
        private readonly ChessAttackMap _chessAttackMap;
        public ChessRules(ChessAttackMap chessAttackMap)
        {
            _chessAttackMap = chessAttackMap
                ?? throw new ArgumentNullException(nameof(chessAttackMap));
        }

        public bool MayPieceMove(ChessPiece? movingPiece, ChessBoardState board)
        {
            return movingPiece is not null &&
                   (board.IsWhiteTurn == (movingPiece.Color == PieceColor.White));
        }

        public void UpdateWhoHasMove(ChessBoardState board)
        {
            board.IsWhiteTurn = !board.IsWhiteTurn;
        }

        // One check for short and long castling, for both colors.
        // attackMap must be built for board.Squares.
        private bool CanCastle(
            ChessBoardState chessBoard,
            PieceColor color,
            bool kingSide,
            ChessAttackMap attackMap)
        {
            int row = color == PieceColor.White ? 7 : 0;
            PieceColor enemyColor = color == PieceColor.White
                ? PieceColor.Black
                : PieceColor.White;

            bool kingMoved = color == PieceColor.White
                ? chessBoard.Castling.IsWhiteKingMoved
                : chessBoard.Castling.IsBlackKingMoved;

            bool rookMoved = color == PieceColor.White
                ? (kingSide ? chessBoard.Castling.IsWhiteRightRookMoved : chessBoard.Castling.IsWhiteLeftRookMoved)
                : (kingSide ? chessBoard.Castling.IsBlackRightRookMoved : chessBoard.Castling.IsBlackLeftRookMoved);

            if (kingMoved || rookMoved)
                return false;

            if (chessBoard.Squares[row, 4] is not ChessPiece king ||
                king.Type != PieceType.King || king.Color != color)
                return false;

            int rookColumn = kingSide ? 7 : 0;

            if (chessBoard.Squares[row, rookColumn] is not ChessPiece rook ||
                rook.Type != PieceType.Rook || rook.Color != color)
                return false;

            // No pieces between the king and the rook.
            int[] emptyColumns = kingSide ? new[] { 5, 6 } : new[] { 1, 2, 3 };
            foreach (int col in emptyColumns)
            {
                if (chessBoard.Squares[row, col] is not null)
                    return false;
            }

            // The king must not be in check before castling.
            if (attackMap.IsAttacked(new Position(row, 4), enemyColor))
                return false;

            // Only the squares the king passes and lands on must be safe.
            // b1/b8 do not have to be.
            int[] kingColumns = kingSide ? new[] { 5, 6 } : new[] { 3, 2 };
            foreach (int col in kingColumns)
            {
                if (attackMap.IsAttacked(new Position(row, col), enemyColor))
                    return false;
            }

            return true;
        }

        // Only the king's destination squares: g1/c1 or g8/c8.
        public void AddCastlingMoves(
            ChessBoardState chessBoard,
            PieceColor color,
            List<PosAndIsAttackedCell> castleMoves)
        {
            int row = color == PieceColor.White ? 7 : 0;
            var attackMap = new ChessAttackMap(chessBoard.Squares);

            if (CanCastle(chessBoard, color, true, attackMap))
                castleMoves.Add(new(new Position(row, 6), false));

            if (CanCastle(chessBoard, color, false, attackMap))
                castleMoves.Add(new(new Position(row, 2), false));
        }

        // Performs castling.
        public bool ProceedCastling(
            ChessBoardState chessBoard,
            Position start,
            Position end)
        {
            if (start.Column != 4 || (start.Row != 0 && start.Row != 7))
                return false;

            int row = start.Row;
            if (end.Row != row || (end.Column != 6 && end.Column != 2))
                return false;

            PieceColor color = row == 7 ? PieceColor.White : PieceColor.Black;
            bool kingSide = end.Column == 6;

            // Check the turn and that e1/e8 really holds the king.
            if (chessBoard.Squares[row, 4] is not ChessPiece king ||
                king.Type != PieceType.King || king.Color != color ||
                !MayPieceMove(king, chessBoard))
                return false;

            var attackMap = new ChessAttackMap(chessBoard.Squares);
            if (!CanCastle(chessBoard, color, kingSide, attackMap))
                return false;

            int rookFrom = kingSide ? 7 : 0;
            int rookTo = kingSide ? 5 : 3;
            ChessPiece rook = chessBoard.Squares[row, rookFrom]!;

            // Change the game state only after all checks.
            chessBoard.Squares[row, 4] = null;
            chessBoard.Squares[row, rookFrom] = null;
            chessBoard.Squares[row, end.Column] = king;
            chessBoard.Squares[row, rookTo] = rook;

            if (color == PieceColor.White)
                chessBoard.Castling.IsWhiteKingMoved = true;
            else
                chessBoard.Castling.IsBlackKingMoved = true;

            chessBoard.KingPositions[color] = end;
            _chessAttackMap.FillTheMaps(chessBoard.Squares);

            // Castling hands the move to the opponent here.
            // Do not switch it a second time.
            UpdateWhoHasMove(chessBoard);
            return true;
        }

        // If a rook is captured on its original square,
        // the matching castling right is lost for good.
        // Call BEFORE replacing the piece on the target square.
        public void RegisterCapturedRook(ChessPiece? capturedPiece, Position at, ChessBoardState chessBoard)
        {
            if (capturedPiece is not { Type: PieceType.Rook })
                return;

            if (capturedPiece.Color == PieceColor.White)
            {
                if (at == new Position(7, 0)) chessBoard.Castling.IsWhiteLeftRookMoved = true;
                if (at == new Position(7, 7)) chessBoard.Castling.IsWhiteRightRookMoved = true;
            }
            else
            {
                if (at == new Position(0, 0)) chessBoard.Castling.IsBlackLeftRookMoved = true;
                if (at == new Position(0, 7)) chessBoard.Castling.IsBlackRightRookMoved = true;
            }
        }
      
        public void UpdateCastleMoveVariables(Position start, ChessBoardState chessBoard)
        {
            switch (start)
            {
                case { Row: 7, Column: 0 }:
                    chessBoard.Castling.IsWhiteLeftRookMoved = true;
                    break;
                case { Row: 7, Column: 7 }:
                    chessBoard.Castling.IsWhiteRightRookMoved = true;
                    break;
                case { Row: 0, Column: 0 }:
                    chessBoard.Castling.IsBlackLeftRookMoved = true;
                    break;
                case { Row: 0, Column: 7 }:
                    chessBoard.Castling.IsBlackRightRookMoved = true;
                    break;
                case { Row: 7, Column: 4 }:
                    chessBoard.Castling.IsWhiteKingMoved = true;
                    break;
                case { Row: 0, Column: 4 }:
                    chessBoard.Castling.IsBlackKingMoved = true;
                    break;
            }
        }
    }
}
