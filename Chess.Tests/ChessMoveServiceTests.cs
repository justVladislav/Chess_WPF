using Xunit;
using Chess.Wpf.Models;
using Chess.Core.Models;

namespace Chess.Tests;

public class ChessMoveServiceTests
{
    [Fact]
    public void Pawn_CanMoveForward_WhenFree()
    {

        var chessBoard = new ChessBoardState();
        // Arrange


        chessBoard.Squares[1, 3] = new ChessPiece
        {
            Type = PieceType.Pawn,
            Color = PieceColor.Black
        };

        chessBoard.KingPositions[PieceColor.Black] = new Position(0, 4);

        chessBoard.KingPositions[PieceColor.White] = new Position(7, 4);

        chessBoard.Squares[0, 4] = new ChessPiece
        {
            Type = PieceType.King,
            Color = PieceColor.Black
        };

        chessBoard.Squares[7, 4] = new ChessPiece
        {
            Type = PieceType.King,
            Color = PieceColor.White
        };

        var service = new ChessMoveService();

        // Act
        var moves = service.GetLegalMoves(
            new Position(1, 3), chessBoard);

        // Assert
        Assert.NotNull(moves);
        Assert.NotEmpty(moves);

        Assert.Equal(2, moves.Count);

        Assert.Contains(moves, m =>
            m.pos == new Position(2, 3) &&
            !m.isAttackedCell);

        Assert.Contains(moves, m =>
            m.pos == new Position(3, 3) &&
            !m.isAttackedCell);

    }

    [Fact]
    public void Pawn_CannotMoveForward_WhenBlocked()
    {
        // Arrange
        var chessBoard = new ChessBoardState();

        chessBoard.Squares[6, 4] = new ChessPiece
        {
            Type = PieceType.Pawn,
            Color = PieceColor.White
        };

        chessBoard.Squares[5, 4] = new ChessPiece
        {
            Type = PieceType.Knight,
            Color = PieceColor.Black
        };

        var service = new ChessMoveService();

        // Act
        var moves = service.GetLegalMoves(
            new Position(6, 4), chessBoard);

        // Assert
        Assert.NotNull(moves);
        Assert.Empty(moves);
    }

    [Fact]
    public void Pawn_CanCaptureEnemyDiagonally()
    {
        var chessBoard = new ChessBoardState();
        // Arrange

        chessBoard.KingPositions[PieceColor.Black] = new Position(0, 4);

        chessBoard.KingPositions[PieceColor.White] = new Position(7, 4);

        chessBoard.Squares[0, 4] = new ChessPiece
        {
            Type = PieceType.King,
            Color = PieceColor.Black
        };

        chessBoard.Squares[7, 4] = new ChessPiece
        {
            Type = PieceType.King,
            Color = PieceColor.White
        };

        chessBoard.Squares[1, 3] = new ChessPiece
        {
            Type = PieceType.Pawn,
            Color = PieceColor.Black
        };

        chessBoard.Squares[2, 4] = new ChessPiece
        {
            Type = PieceType.Knight,
            Color = PieceColor.White
        };
        var service = new ChessMoveService();
        var moves = service.GetLegalMoves(
            new Position(1, 3), chessBoard);

        Assert.NotNull(moves);
        Assert.Equal(3, moves.Count);

        Assert.Contains(moves, m =>
            m.pos == new Position(2, 4) &&
            m.isAttackedCell);

    }

    [Fact]
    public void Rook_CannotExposeOwnKingToCheck()
    {

        var chessBoard = new ChessBoardState();
        var chessAttackMap = new ChessAttackMap(chessBoard.Squares);
        var chessRules = new ChessRules(chessAttackMap);
        // Arrange

        chessBoard.KingPositions[PieceColor.Black] = new Position(7, 7);

        chessBoard.KingPositions[PieceColor.White] = new Position(0, 3);

        chessBoard.Squares[0, 3] = new ChessPiece
        {
            Type = PieceType.King,
            Color = PieceColor.White
        };

        chessBoard.Squares[1, 3] = new ChessPiece
        {
            Type = PieceType.Rook,
            Color = PieceColor.White
        };

        chessBoard.Squares[7, 7] = new ChessPiece
        {
            Type = PieceType.King,
            Color = PieceColor.Black
        };
        chessBoard.Squares[7, 3] = new ChessPiece
        {
            Type = PieceType.Rook,
            Color = PieceColor.Black
        };

        chessAttackMap.FillTheMaps(chessBoard.Squares);

        var service = new ChessMoveService();
        var moves = service.GetLegalMoves(
            new Position(1, 3), chessBoard);


        Assert.NotNull(moves);

        // The rook cannot step aside and expose a check
        Assert.DoesNotContain(moves, m =>
            m.pos == new Position(1, 4));

        // But it can move along the pin line
        Assert.Contains(moves, m =>
            m.pos == new Position(6, 3));
    }

    [Fact]
    public void EnPassatMove()
    {

        var chessBoard = new ChessBoardState();

        chessBoard.Squares[3, 4] = new ChessPiece
        {
            Type = PieceType.Pawn,
            Color = PieceColor.White
        };

        chessBoard.Squares[3, 3] = new ChessPiece
        {
            Type = PieceType.Pawn,
            Color = PieceColor.Black
        };


        chessBoard.KingPositions[PieceColor.Black] = new Position(0, 4);

        chessBoard.KingPositions[PieceColor.White] = new Position(7, 4);

        chessBoard.Squares[0, 4] = new ChessPiece
        {
            Type = PieceType.King,
            Color = PieceColor.Black
        };

        chessBoard.Squares[7, 4] = new ChessPiece
        {
            Type = PieceType.King,
            Color = PieceColor.White
        };


        chessBoard.Squares[1, 4] = new ChessPiece
        {
            Type = PieceType.Rook,
            Color = PieceColor.Black
        };

        chessBoard.EnPassantTarget = new Position(2, 3);
        var service = new ChessMoveService();
        var moves = service.GetLegalMoves(
        new Position(3, 4), chessBoard);

        Assert.NotNull(moves);
        Assert.Single(moves);

        // Forward move is allowed
        Assert.Contains(moves, m =>
            m.pos == new Position(2, 4));

        // En passant is not allowed
        Assert.DoesNotContain(moves, m =>
            m.pos == new Position(2, 3));

        //Assert.Contains(moves, m =>
        //    m.pos == new Position(2, 3) &&
        //    !m.isAttackedCell);

        //Assert.Contains(moves, m =>
        //    m.pos == new Position(3, 3) &&
        //    m.isAttackedCell);

    }

    [Fact]
    public void Knight_CannotMove_WhenPinned()
    {
        var chessBoard = new ChessBoardState();

        chessBoard.Squares[7, 4] = new ChessPiece
        {
            Type = PieceType.King,
            Color = PieceColor.White
        };

        chessBoard.Squares[6, 4] = new ChessPiece
        {
            Type = PieceType.Knight,
            Color = PieceColor.White
        };

        chessBoard.Squares[0, 4] = new ChessPiece
        {
            Type = PieceType.Rook,
            Color = PieceColor.Black
        };

        chessBoard.Squares[0, 0] = new ChessPiece
        {
            Type = PieceType.King,
            Color = PieceColor.Black
        };


        chessBoard.KingPositions[PieceColor.Black] = new Position(0, 0);

        chessBoard.KingPositions[PieceColor.White] = new Position(7, 4);

        var service = new ChessMoveService();
        var moves = service.GetLegalMoves(
        new Position(6, 4), chessBoard);

        Assert.NotNull(moves);
        Assert.Empty(moves);

    }
}