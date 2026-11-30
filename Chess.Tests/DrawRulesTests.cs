using Chess.Core.Models;

namespace Chess.Tests
{
    // Draws by rule, and a fallen flag against insufficient material.
    public class DrawRulesTests
    {
        private const PieceColor W = PieceColor.White;
        private const PieceColor B = PieceColor.Black;

        // An empty board with the given pieces, White to move, no castling
        private static ChessGame Setup(params (int Row, int Column, PieceType Type, PieceColor Color)[] pieces)
        {
            var game = new ChessGame();
            Array.Clear(game.Board.Squares);

            foreach (var (row, column, type, color) in pieces)
            {
                game.Board.Squares[row, column] = new ChessPiece { Type = type, Color = color };

                if (type == PieceType.King)
                    game.Board.KingPositions[color] = new Position(row, column);
            }

            game.Board.Castling = new CastlingRights
            {
                IsWhiteKingMoved = true,
                IsBlackKingMoved = true
            };

            return game;
        }

        private static void Play(ChessGame game, int fromRow, int fromColumn, int toRow, int toColumn) =>
            Assert.True(game.TryMove(new Position(fromRow, fromColumn), new Position(toRow, toColumn)),
                $"move ({fromRow},{fromColumn}) → ({toRow},{toColumn}) was not accepted");

        #region Insufficient material

        [Fact]
        public void KingAndKnightVsKing_IsDrawAfterMove()
        {
            ChessGame game = Setup(
                (7, 4, PieceType.King, W), (7, 1, PieceType.Knight, W),
                (0, 4, PieceType.King, B));

            Play(game, 7, 1, 5, 2);                       // Nb1–c3

            Assert.Equal(new GameResult(null, GameEndReason.InsufficientMaterial), game.GetResult());
        }

        [Theory]
        [InlineData(5, true)]    // bishops c1 and f8: squares of the same color
        [InlineData(2, false)]   // bishops c1 and c8: different colors, mate is possible
        public void BishopsVsBishops_DrawOnlyOnSameColor(int blackBishopColumn, bool draw)
        {
            ChessGame game = Setup(
                (7, 4, PieceType.King, W), (7, 2, PieceType.Bishop, W),
                (0, 4, PieceType.King, B), (0, blackBishopColumn, PieceType.Bishop, B));

            Assert.Equal(draw, game.IsInsufficientMaterial());
        }

#endregion

        #region Repetition

        [Fact]
        public void SamePositionThreeTimes_IsDraw()
        {
            var game = new ChessGame();

            // Knights out and back twice: the starting position occurs for the third time
            for (int round = 0; round < 2; round++)
            {
                Play(game, 7, 6, 5, 5);                   // Ng1–f3
                Play(game, 0, 6, 2, 5);                   // Ng8–f6
                Play(game, 5, 5, 7, 6);                   // Nf3–g1

                if (round == 1)
                    Assert.Null(game.GetResult());        // only twice so far

                Play(game, 2, 5, 0, 6);                   // Nf6–g8
            }

            Assert.Equal(new GameResult(null, GameEndReason.ThreefoldRepetition), game.GetResult());
        }

#endregion

        #region 50-move rule

        [Fact]
        public void HalfMoveClock_ResetsOnPawnMove()
        {
            var game = new ChessGame();

            Play(game, 7, 6, 5, 5);                       // Ng1–f3
            Assert.Equal(1, game.HalfMoveClock);

            Play(game, 1, 4, 3, 4);                       // e7–e5
            Assert.Equal(0, game.HalfMoveClock);
        }

        [Fact]
        public void HundredQuietPlies_IsDraw()
        {
            // Kings on h1 and h8, the rooks run their own loops of different length
            // (14 and 12 squares): no repeated positions, no captures, no pawn moves.
            ChessGame game = Setup(
                (7, 7, PieceType.King, W), (6, 0, PieceType.Rook, W),
                (0, 7, PieceType.King, B), (1, 1, PieceType.Rook, B));

            var whitePath = Enumerable.Range(0, 7).Select(c => (6, c))
                .Concat(Enumerable.Range(0, 7).Reverse().Select(c => (5, c))).ToArray();
            var blackPath = Enumerable.Range(1, 6).Select(c => (1, c))
                .Concat(Enumerable.Range(1, 6).Reverse().Select(c => (2, c))).ToArray();

            for (int ply = 0; ply < 100; ply++)
            {
                Assert.Null(game.GetResult());

                var path = ply % 2 == 0 ? whitePath : blackPath;
                int step = ply / 2;
                var (fromRow, fromColumn) = path[step % path.Length];
                var (toRow, toColumn) = path[(step + 1) % path.Length];

                Play(game, fromRow, fromColumn, toRow, toColumn);
            }

            Assert.Equal(100, game.HalfMoveClock);
            Assert.Equal(new GameResult(null, GameEndReason.FiftyMoveRule), game.GetResult());
        }

#endregion

        #region Fallen flag and material

        [Theory]
        // Black has a bare king: draw
        [InlineData(false, false, false)]
        // Black has a knight, White a pawn: the pawn can block the king's square, so a win
        [InlineData(true, true, true)]
        // Black has a knight, White a bare king: mate is impossible, draw
        [InlineData(true, false, false)]
        public void WhiteFlag_DependsOnBlackMaterial(bool blackKnight, bool whitePawn, bool blackWins)
        {
            var pieces = new List<(int, int, PieceType, PieceColor)>
            {
                (7, 4, PieceType.King, W),
                (0, 4, PieceType.King, B)
            };

            if (blackKnight) pieces.Add((0, 1, PieceType.Knight, B));
            if (whitePawn) pieces.Add((6, 0, PieceType.Pawn, W));

            GameResult result = Setup(pieces.ToArray()).TimeoutResult(loser: W);

            Assert.Equal(
                blackWins
                    ? new GameResult(B, GameEndReason.Timeout)
                    : new GameResult(null, GameEndReason.TimeoutVsInsufficientMaterial),
                result);
        }

        #endregion
    }
}
