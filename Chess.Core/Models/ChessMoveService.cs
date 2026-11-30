


namespace Chess.Core.Models
{

    public record struct PosAndIsAttackedCell(Position pos, bool isAttackedCell);
    public class ChessMoveService
    {   
        public ChessMoveService()
        {
            
        }

        private void AddEnPassantMove(
            Position from,
            ChessPiece movingPiece,
            ChessBoardState board,
            List<PosAndIsAttackedCell> moves)
        {
            if (board.EnPassantTarget is not Position target)
                return;

            int direction = movingPiece.Color == PieceColor.White
                ? -1 : 1;

            // The pawn must reach the target square diagonally
            if (target.Row != from.Row + direction ||
                Math.Abs(target.Column - from.Column) != 1)
                return;

            // The target square must be empty
            if (board.Squares[target.Row, target.Column] is not null)
                return;

            // An enemy pawn must stand next to it
            if (board.Squares[from.Row, target.Column]
                is not ChessPiece victim ||
                victim.Type != PieceType.Pawn ||
                victim.Color == movingPiece.Color)
                return;

            // Pseudo-legal move: king safety still has to be checked
            moves.Add(new(target, true));
        }

        public IReadOnlyList<PosAndIsAttackedCell> ? GetLegalMoves(Position from, ChessBoardState chessBoardState)
        {   

            if (chessBoardState.Squares?[from.Row, from.Column] is not ChessPiece movingPiece)
                return [];

            var _chessAttackMap = new ChessAttackMap(chessBoardState.Squares);

            var _LegalMoves = new List<PosAndIsAttackedCell>();

            switch (movingPiece.Type)
            {
                case PieceType.Pawn:
                {
                    if (chessBoardState.Squares is null)
                        break;

                    int direction = movingPiece.Color == PieceColor.White ? -1 : 1;
                    int initialRow = movingPiece.Color == PieceColor.White ? 6 : 1;

                    int nextRow = from.Row + direction;

                    if (nextRow < 0 || nextRow >= 8)
                        break;

                    // 1. Forward
                    if (chessBoardState.Squares[nextRow, from.Column] is null)
                    {

                        if (_chessAttackMap.IsKingSafeAfterMove(from,
                            new Position(nextRow, from.Column),
                            chessBoardState))
                        {
                            _LegalMoves.Add(new(
                            new Position(nextRow, from.Column), false));
                        }    

                        // Double step from the starting square
                        int doubleRow = from.Row + direction * 2;

                        if (from.Row == initialRow &&
                            doubleRow >= 0 && doubleRow < 8 &&
                            chessBoardState.Squares[doubleRow, from.Column] is null)
                        {
                            if (_chessAttackMap.IsKingSafeAfterMove(from,
                                new Position(doubleRow, from.Column),
                                chessBoardState))
                            {

                                _LegalMoves.Add(new(
                                new Position(doubleRow, from.Column), false));
                            }
                        }
                    }

                    List<PosAndIsAttackedCell> enPassantMoves = new();

                    // 2. Diagonal capture
                    foreach (int offset in new[] { -1, 1 })
                    {
                        int col = from.Column + offset;

                        if (col < 0 || col >= 8)
                            continue;                       

                        if (chessBoardState.Squares[nextRow, col] is ChessPiece target &&
                            target.Color != movingPiece.Color)
                        {
                            if (!_chessAttackMap.IsKingSafeAfterMove(
                            from,
                            new Position(nextRow, col), 
                            chessBoardState)) continue;                          

                            _LegalMoves.Add(new(
                            new Position(nextRow, col), true));
                        }

                        AddEnPassantMove(from, movingPiece, chessBoardState, enPassantMoves);
                    }

                    if(enPassantMoves.Count > 0)
                    {
                        foreach (var move in enPassantMoves)
                        {                           

                            if (!_chessAttackMap.IsKingSafeAfterMove(
                            from,
                            move.pos,
                            chessBoardState)) continue;

                            _LegalMoves.Add(move);

                        }

                    }

                    break;
                }

                case PieceType.Rook:

                    MarkBishopRookMoves(from, MoveDirections.rookDirections, chessBoardState.Squares, _LegalMoves, chessBoardState);
                    break;

                case PieceType.Knight:
                    MarkKnightMoves(from, chessBoardState.Squares, _LegalMoves, chessBoardState);                    
                    break;

                case PieceType.Bishop:
                    MarkBishopRookMoves(from, MoveDirections.bishopDirections, chessBoardState.Squares, _LegalMoves, chessBoardState);

                    break;

                case PieceType.Queen:
                    MarkBishopRookMoves(from, MoveDirections.rookDirections, chessBoardState.Squares, _LegalMoves, chessBoardState);
                    MarkBishopRookMoves(from, MoveDirections.bishopDirections, chessBoardState.Squares, _LegalMoves, chessBoardState);

                    break;

                case PieceType.King:
                    MarkBishopRookMoves(from, MoveDirections.rookDirections, chessBoardState.Squares, _LegalMoves, chessBoardState);
                    MarkBishopRookMoves(from, MoveDirections.bishopDirections, chessBoardState.Squares, _LegalMoves, chessBoardState);

                    var chessRules = new ChessRules(_chessAttackMap);
                    chessRules.AddCastlingMoves(chessBoardState, movingPiece.Color, _LegalMoves);

                    break;
            }

            return _LegalMoves;
        }

        public void MarkKnightMoves(Position piecePos, ChessPiece?[,] squares, List<PosAndIsAttackedCell> _LegalMoves, ChessBoardState chessBoardState)
        {
            if (squares[piecePos.Row, piecePos.Column]
                is not ChessPiece piece)
                return;

            var _chessAttackMap = new ChessAttackMap(squares);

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
                    var target = squares[row, col];

                    // Own pieces and the enemy king are not valid targets
                    if (target?.Color == piece.Color ||
                        target?.Type == PieceType.King)
                        continue;

                    var to = new Position(row, col);

                    if (!_chessAttackMap.IsKingSafeAfterMove(
                        piecePos,
                        to, 
                        chessBoardState))
                        continue;

                    _LegalMoves.Add(new(to, target is not null));
                }
            }
            return;
        }


        private void MarkBishopRookMoves(
                        Position piecePos,
                        (int dr, int dc)[] directions,
                        ChessPiece?[,] squares, 
                        List<PosAndIsAttackedCell> _LegalMoves,
                        ChessBoardState chessBoardState)
        {
            if (squares[piecePos.Row, piecePos.Column]
                is not ChessPiece movingPiece)
                return;

            var _chessAttackMap = new ChessAttackMap(squares);

            bool isKing = movingPiece.Type == PieceType.King;

            foreach (var (dr, dc) in directions)
            {
                int row = piecePos.Row + dr;
                int col = piecePos.Column + dc;

                while (row >= 0 && row < 8 &&
                       col >= 0 && col < 8)
                {
                    var target = squares[row, col];

                    if (target?.Color == movingPiece.Color)
                        break;

                    // The king cannot be captured
                    if (target?.Type == PieceType.King)
                        break;

                    bool isKingSafe = _chessAttackMap.IsKingSafeAfterMove(
                                        piecePos,
                                        new Position(row, col),
                                        chessBoardState);

                    if (isKingSafe)
                    {
                        _LegalMoves.Add(new(
                            new Position(row, col),
                            target is not null));
                    }


                    // A capture stops the slide
                    // The king moves one square only
                    if (target is not null || isKing)
                        break;

                    row += dr;
                    col += dc;
                }
            }
        }

    }


}
