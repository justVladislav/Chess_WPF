using Chess.Core.Models;


namespace Learning_C_.Models
{

    public class ChessMoveValidator {


        private ChessPiece?[,]? _Squares = null;
        public ChessAttackMap chessAttackMap;

        public ChessMoveService _moveService;

        public ChessMoveValidator(ChessPiece?[,] Squares)
        { 

            _moveService = new ChessMoveService();
            _Squares = Squares;
            chessAttackMap = new ChessAttackMap(_Squares);
        }

        public bool IsValidMove(ChessBoardState board, Position start, Position end)
        {
            
            if (start.Row == end.Row && start.Column == end.Column)
                return false;

            if (board.Squares[start.Row, start.Column] is not ChessPiece movingPiece)
                return false;


            if (movingPiece.Type == PieceType.Pawn)
            {
                if (IsPawnValidMove(board, start, end))
                    return true;
            }
            else if (movingPiece.Type == PieceType.Bishop)
            {

                int deltaX = Math.Abs(end.Column - start.Column);
                int deltaY = Math.Abs(end.Row - start.Row);

                if (deltaX == deltaY)
                {
                    return IsPathClear(board, start, end);
                }
            }
            else if (movingPiece.Type == PieceType.Rook)
            {
                return IsRookValidMove(start, end) && IsPathClear(board, start, end);
            }
            else if (movingPiece.Type == PieceType.Knight)
            {
                return IsKnightValidMove(board, start, end);

            }
            else if (movingPiece.Type == PieceType.Queen)
            {
                int deltaX = Math.Abs(end.Column - start.Column);
                int deltaY = Math.Abs(end.Row - start.Row);

                if ((deltaX == 0 || deltaY == 0) || (deltaX == deltaY))
                {
                    return IsPathClear(board, start, end);
                }
            }
            else if (movingPiece.Type == PieceType.King)
            {
                int deltaX = Math.Abs(end.Column - start.Column);
                int deltaY = Math.Abs(end.Row - start.Row);

                if ((deltaX <= 1 && deltaY <= 1))
                {
                    var pieceColor = movingPiece.Color == PieceColor.White ? PieceColor.Black : PieceColor.White;
                    return IsPathClear(board, start, end) && !chessAttackMap.IsAttacked(new Position(end.Row, end.Column), pieceColor);
                }
            }

            return false;
        }
        private bool IsPathClear(ChessBoardState board, Position start, Position end)
        {

            if (board.Squares[start.Row, start.Column] is not ChessPiece movingPiece)
                return false;

            if (movingPiece.Type == PieceType.Pawn)
            {
                return IsPawnPathClear(board, start, end);

            }
            else if (movingPiece.Type == PieceType.Rook)
            {
                return IsRookPathClear(board, start, end);


            }
            else if (movingPiece.Type == PieceType.Bishop)
            {
                return IsBishopPathClear(board, start, end);

            }
            else if (movingPiece.Type == PieceType.Queen || movingPiece.Type == PieceType.King)
            {

                if (start.Row == end.Row || start.Column == end.Column)
                {
                    return IsRookPathClear(board, start, end);
                }
                else
                {
                    return IsBishopPathClear(board, start, end);
                }

            }

            return true;
        }
        private bool IsRookPathClear(ChessBoardState board, Position start, Position end)
        {
            if (board.Squares[start.Row, start.Column] is not ChessPiece movingPiece)
                return false;

            int startY = start.Row;
            int endY = end.Row;
            int startX = start.Column;
            int endX = end.Column;

            if (startY != endY)
            {
                int step = endY > startY ? 1 : -1;
                int stepY = startY + step;

                for (int i = 0; i < Math.Abs(endY - startY) - 1; ++i)
                {
                    if (board.Squares[stepY, startX] is not null && (stepY != endY))
                    {
                        return false;
                    }

                    stepY += step;
                }

            }
            else if (startX != endX)
            {
                int step = end.Column > start.Column ? 1 : -1;
                int stepX = startX + step;

                for (int i = 0; i < Math.Abs(endX - startX) - 1; ++i)
                {

                    if (board.Squares[startY, stepX] is not null && (stepX != endX))
                    {
                        return false;
                    }
                    stepX += step;
                }

            }

            return IsDestinationValid(board, start, end);
        }
        private bool IsBishopPathClear(ChessBoardState board, Position start, Position end)
        {

            if (board.Squares[start.Row, start.Column] is not ChessPiece movingPiece)
                return false;

            int stepX = end.Column > start.Column ? 1 : -1;
            int stepY = end.Row > start.Row ? 1 : -1;

            int x = start.Column + stepX;
            int y = start.Row + stepY;

            while (x != end.Column && y != end.Row)
            {
                if (board.Squares[y, x] is not null)
                {
                    return false;
                }
                x += stepX;
                y += stepY;
            }

            return IsDestinationValid(board, start, end);
        }
        private bool IsPawnPathClear(ChessBoardState board, Position start, Position end)
        {

            if (board.Squares[start.Row, start.Column] is not ChessPiece movingPiece)
                return false;

            int direction = movingPiece.Color == PieceColor.White ? -1 : 1;
            int dX = Math.Abs(end.Row - start.Row);

            for (int i = 1; i <= dX; i++)
            {
                
                if (board.Squares[start.Row + (i * direction), start.Column] is not null)
                    return false;              

            }
           

            return true;
        }
        private bool IsPawnValidMove(ChessBoardState board, Position start, Position end)
        {
            if (board.Squares[start.Row, start.Column] is not ChessPiece movingPiece)
                return false;

            int direction = movingPiece.Color == PieceColor.White ? -1 : 1;
            int dx = end.Column - start.Column;
            int dy = (end.Row - start.Row) * direction;

            int initialRow = direction < 0 ? 6 : 1;

            bool isForwardMove = dx == 0 && dy == 1;
            bool isFirstMove = dx == 0 && dy == 2 && start.Row == initialRow;
            bool isCapture = Math.Abs(dx) == 1 && dy == 1;

            bool _isEnemyPiece = IsEnemyPiece(board, start, end);


            if ((isForwardMove || isFirstMove) && IsPawnPathClear(board, start, end))
            {
                return true; 
            }
            else if(isCapture)
            {
                return _isEnemyPiece;
            }

            return false;

        }
        private bool IsRookValidMove(Position start, Position end)
        {

            int startX = start.Column, startY = start.Row;
            int endX = end.Column, endY = end.Row;

            bool isVerticalMove = startX == endX && Math.Abs(endY - startY) >= 1;
            bool isHorizontalMove = startY == endY && Math.Abs(endX - startX) >= 1;

            return isVerticalMove || isHorizontalMove;
        }
        private bool IsKnightValidMove(ChessBoardState board, Position start, Position end)
        {

            int deltaX = Math.Abs(end.Column - start.Column);
            int deltaY = Math.Abs(end.Row - start.Row);

            if ((deltaX == 2 && deltaY == 1) || (deltaX == 1 && deltaY == 2))
            {
                return IsDestinationValid(board, start, end);
            }

            return false;
        }
        public bool IsEnemyPiece(ChessBoardState board, Position start, Position end)
        {
            if (board.Squares[start.Row, start.Column] is not ChessPiece movingPiece)
                return false;

            else if (board.Squares[end.Row, end.Column] is not ChessPiece targetPiece)
            {
                return false;   
            }
            else
            {               
                return movingPiece.Color != targetPiece?.Color;
            }
        }
        public bool IsMyPiece(ChessBoardState board, Position start, Position end)
        {
            if (board.Squares[start.Row, start.Column] is not ChessPiece movingPiece)
                return false;

            else if (board.Squares[end.Row, end.Column] is not ChessPiece targetPiece)
            {
                return false;
            }
            else
            {
                return movingPiece.Color == targetPiece?.Color;
            }
        }
        private bool IsDestinationValid(ChessBoardState board, Position start, Position end)
        {

            return !IsMyPiece(board, start, end);
        }



    }
}
