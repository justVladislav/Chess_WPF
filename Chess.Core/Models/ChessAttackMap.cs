

namespace Chess.Core.Models
{
    
    public sealed class ChessAttackMap
    {   
        private bool[,] _whiteAttacks = new bool[8, 8];
        private bool[,] _blackAttacks = new bool[8, 8];      
        private ChessPiece?[,]? _Squares = null;        
        public ChessAttackMap (ChessPiece?[,] Squares)
        {
            _Squares = Squares;      
            FillTheMaps(_Squares);
        }

        public bool IsAttacked(Position position, PieceColor byColor)
        {   

            var map = byColor == PieceColor.White
                ? _whiteAttacks
                : _blackAttacks;

            return map[position.Row, position.Column];
        }
     
        public void FillTheMaps(ChessPiece?[,] Squares)
        {
            _whiteAttacks = new bool[8, 8];
            _blackAttacks = new bool[8, 8];

            for (int row = 0; row < 8; ++row)
            {
                for(int col = 0; col < 8; ++col)
                {
                    if (Squares[row, col] is not ChessPiece movingPiece)
                        continue;       

                   CheckPieceMove(new Position(row, col), Squares);
                }
            }

        }
        public bool IsKingCheckMate(PieceColor kingColor, ChessBoardState chessBoard)
        {
            PieceColor enemyColor = kingColor == PieceColor.White
                ? PieceColor.Black
                : PieceColor.White;
            

            Position kingPosition = chessBoard._kingPositions[kingColor];

            return IsAttacked(kingPosition, enemyColor)
                    && !HasAnyLegalMove(kingColor, chessBoard);
        }

        public bool HasAnyLegalMove(PieceColor kingColor, ChessBoardState chessBoard)
        {
            if (chessBoard.Squares is null)
                return false;

            PieceColor enemyColor = kingColor == PieceColor.White
                ? PieceColor.Black
                : PieceColor.White;

            for (int row = 0; row < 8; row++)
            {
                for (int col = 0; col < 8; col++)
                {
                    var piece = chessBoard.Squares[row, col];

                    if (piece is null || piece.Color != kingColor)
                        continue;                  

                    var chessMoveService = new ChessMoveService();
                    if (piece is null || piece.Color != kingColor)
                        continue;

                    var moves = chessMoveService.GetLegalMoves(
                        new Position(row, col),
                        chessBoard);

                    if (moves?.Count > 0)
                        return true;
                }
            }

            return false;
        }

        public bool IsKingSafeAfterMove(Position from, 
                                        Position to, 
                                        ChessBoardState chessBoard)
        {
            if (chessBoard.Squares?[from.Row, from.Column] is not ChessPiece movingPiece)
                return false;

            var simulated = (ChessPiece?[,])chessBoard.Squares.Clone();


            PieceColor enemyColor = movingPiece.Color == PieceColor.White
                ? PieceColor.Black
                : PieceColor.White;

            bool isEnPassant =
                movingPiece.Type == PieceType.Pawn &&
                chessBoard.EnPassantTarget == to &&
                Math.Abs(from.Column - to.Column) == 1 &&
                chessBoard.Squares[to.Row, to.Column] is null &&
                chessBoard.Squares[from.Row, to.Column] is ChessPiece victim &&
                victim.Type == PieceType.Pawn &&
                victim.Color != movingPiece.Color;

            if (isEnPassant)
            {
                simulated?[from.Row, to.Column] = null;
            }
            simulated?[to.Row, to.Column] = movingPiece;
            simulated?[from.Row, from.Column] = null;

            // Если двигается король, его позиция изменилась
            Position kingPosition = movingPiece.Type == PieceType.King
                ? to
                : chessBoard._kingPositions[movingPiece.Color];

            var simulatedAttackMap = new ChessAttackMap(simulated!);

            if (!simulatedAttackMap.IsAttacked(kingPosition, enemyColor))
                return true;

            return false;
        }

        private void MarkBishopRookAttacks(Position piecePos, (int dr, int dc)[] directions, ChessPiece?[,] Squares)
        {
            if (Squares?[piecePos.Row, piecePos.Column] is not ChessPiece movingPiece)
                return;

            var map = movingPiece.Color == PieceColor.White
                    ? _whiteAttacks
                    : _blackAttacks;

            bool isKing = movingPiece.Type == PieceType.King;

            foreach (var (dr, dc) in directions)
            {
                int row = piecePos.Row + dr;
                int col = piecePos.Column + dc;

                while (row >= 0 && row < 8
                    && col >= 0 && col < 8)
                {
                    map[row, col] = true;                 

                    if (Squares?[row, col] is not null)
                    {                        
                        break;
                    }

                    if (isKing)
                        break;

                    row += dr;
                    col += dc;                    

                }
            }

        }

        public void MarkKnightAttacks(Position piecePos, ChessPiece?[,] Squares)
        {
            if (Squares?[piecePos.Row, piecePos.Column]
                is not ChessPiece piece)
                return;

            var map = piece.Color == PieceColor.White
                ? _whiteAttacks
                : _blackAttacks;

            var byColor = piece.Color == PieceColor.White 
                ? PieceColor.White 
                : PieceColor.Black;

            foreach (var (dr, dc) in MoveDirections.knightDirections)
            {
                int row = piecePos.Row + dr;
                int col = piecePos.Column + dc;

                if (row >= 0 && row < 8 &&
                    col >= 0 && col < 8)
                {
                    map[row, col] = true;                    
                }
            }
        }

        private void CheckPieceMove(Position piecePos, ChessPiece?[,] Squares)
        {
            if (Squares?[piecePos.Row, piecePos.Column] is not ChessPiece movingPiece)
                return;          

            var map = movingPiece.Color == PieceColor.White
               ? _whiteAttacks
               : _blackAttacks;

            switch (movingPiece.Type)
            {
                case PieceType.Pawn:

                    int direction = movingPiece.Color == PieceColor.White ? -1 : 1;
                    int forward = piecePos.Row + direction;

                    if (forward < 0 || forward >= 8)
                        break;

                    foreach (int offset in new[] { -1, 1 })
                    {
                        int col = piecePos.Column + offset;

                        if (col >= 0 && col < 8)
                            map[forward, col] = true;
                    }

                    break;

                case PieceType.Rook:

                    MarkBishopRookAttacks(piecePos, MoveDirections.rookDirections, Squares);
                    break;

                case PieceType.Knight:
                    MarkKnightAttacks(piecePos, Squares);
                    break;

                case PieceType.Bishop:
                    MarkBishopRookAttacks(piecePos, MoveDirections.bishopDirections, Squares);

                    break;

                case PieceType.Queen:
                    MarkBishopRookAttacks(piecePos, MoveDirections.rookDirections, Squares);
                    MarkBishopRookAttacks(piecePos, MoveDirections.bishopDirections, Squares);

                    break;

                case PieceType.King:
                    MarkBishopRookAttacks(piecePos, MoveDirections.rookDirections, Squares);
                    MarkBishopRookAttacks(piecePos, MoveDirections.bishopDirections, Squares);
                    break;
            }    

            return;
        }

    }
}

