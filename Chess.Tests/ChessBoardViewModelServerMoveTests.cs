using Chess.Core.Models;
using Chess.Wpf.Services;
using Chess.Tests.Support;
using Chess.Wpf.ViewModels;

namespace Chess.Tests
{
    // ChessBoardViewModel.ApplyServerMoveAsync applies a server move
    // only if the game number and the half-move number match.
    // No server is needed: the connection is created but not connected, so
    // the snapshot request (ResyncAsync) does nothing and only the rule itself is visible.
    public class ChessBoardViewModelServerMoveTests : IDisposable
    {
        private static readonly Position E2 = new(6, 4);
        private static readonly Position E4 = new(4, 4);
        private static readonly Position E7 = new(1, 4);
        private static readonly Position E5 = new(3, 4);
        private static readonly Position D2 = new(6, 3);
        private static readonly Position D4 = new(4, 3);

        private readonly UiThread _ui = new();

        public void Dispose() => _ui.Dispose();

        // The board is created on the UI thread, as in the app.
        private Task WithBoardAsync(Func<ChessBoardViewModel, Task> test) =>
            _ui.RunAsync(async () =>
            {
                // Nobody listens on this address, and the service never connects to it.
                await using var connection =
                    new ChessConnectionService("http://127.0.0.1:9/chess");

                await test(new ChessBoardViewModel(connection, new FakeDialogService()));
            });

        private static AppliedMove Move(
            int game,
            int ply,
            Position from,
            Position to,
            long whiteMilliseconds = 180_000,
            long blackMilliseconds = 180_000)
        {
            // After an odd half-move Black is to move, after an even one White
            PieceColor activePlayer = ply % 2 == 1
                ? PieceColor.Black
                : PieceColor.White;

            var clock = new ClockSnapshot(
                whiteMilliseconds,
                blackMilliseconds,
                activePlayer,
                IsRunning: false,            // stopped clocks do not tick, so values compare exactly
                DateTimeOffset.UtcNow);

            return new AppliedMove(game, ply, from, to, clock, Result: null);
        }

        private static int ShownMoves(ChessBoardViewModel board) =>
            board.HistoryPanel.WhiteMoves.Count + board.HistoryPanel.BlackMoves.Count;

        private static ChessPiece? PieceAt(ChessBoardViewModel board, Position position) =>
            board.ChessBoardCells
                .Single(c => c.Row == position.Row && c.Column == position.Column)
                .Piece;

        [Fact]
        public Task MoveWithExpectedNumbers_IsAppliedToBoardHistoryAndClock() =>
            WithBoardAsync(async board =>
            {
                board.Start(3, 0, currentGameNumber: 1, GameSessionMode.Online);

                await board.ApplyServerMoveAsync(
                    Move(game: 1, ply: 1, E2, E4, whiteMilliseconds: 170_000));

                // The piece moved on the squares the UI shows
                Assert.Null(PieceAt(board, E2));
                Assert.Equal(PieceType.Pawn, PieceAt(board, E4)?.Type);
                Assert.Equal(PieceColor.White, PieceAt(board, E4)?.Color);

                // The move is in the history
                Assert.Single(board.HistoryPanel.WhiteMoves);
                Assert.Empty(board.HistoryPanel.BlackMoves);

                // The clock comes from the same message, there is no second ClockUpdated
                Assert.NotNull(board.HistoryPanel.Clock);
                Assert.Equal(TimeSpan.FromSeconds(170), board.HistoryPanel.Clock.WhiteTime);
                Assert.Equal(TimeSpan.FromSeconds(180), board.HistoryPanel.Clock.BlackTime);
            });

        [Fact]
        public Task MovesInOrder_AreAppliedOneAfterAnother() =>
            WithBoardAsync(async board =>
            {
                board.Start(3, 0, currentGameNumber: 1, GameSessionMode.Online);

                await board.ApplyServerMoveAsync(Move(game: 1, ply: 1, E2, E4));
                await board.ApplyServerMoveAsync(Move(game: 1, ply: 2, E7, E5));
                await board.ApplyServerMoveAsync(Move(game: 1, ply: 3, D2, D4));

                Assert.Equal(3, ShownMoves(board));
                Assert.Equal(2, board.HistoryPanel.WhiteMoves.Count);
                Assert.Single(board.HistoryPanel.BlackMoves);
                Assert.Equal(PieceColor.Black, PieceAt(board, E5)?.Color);
                Assert.Equal(PieceColor.White, PieceAt(board, D4)?.Color);
            });

        [Theory]
        [InlineData(1)]   // late message from a previous game
        [InlineData(3)]   // a game the board does not know has started
        public Task MoveOfAnotherGame_IsNotApplied(int messageGameNumber) =>
            WithBoardAsync(async board =>
            {
                board.Start(3, 0, currentGameNumber: 2, GameSessionMode.Online);

                await board.ApplyServerMoveAsync(
                    Move(messageGameNumber, ply: 1, E2, E4));

                Assert.Equal(0, ShownMoves(board));
                Assert.NotNull(PieceAt(board, E2));
                Assert.Null(PieceAt(board, E4));
            });

        [Theory]
        [InlineData(0)]
        [InlineData(2)]   // one move missed
        [InlineData(5)]
        public Task MoveWithUnexpectedPly_IsNotAppliedBlindly(int ply) =>
            WithBoardAsync(async board =>
            {
                board.Start(3, 0, currentGameNumber: 1, GameSessionMode.Online);

                // The move e2-e4 itself is legal in the starting position; only the number is wrong.
                await board.ApplyServerMoveAsync(Move(game: 1, ply, E2, E4));

                Assert.Equal(0, ShownMoves(board));
                Assert.NotNull(PieceAt(board, E2));
                Assert.Null(PieceAt(board, E4));
            });

        [Fact]
        public Task RepeatedMessage_IsNotAppliedTwice() =>
            WithBoardAsync(async board =>
            {
                board.Start(3, 0, currentGameNumber: 1, GameSessionMode.Online);

                AppliedMove move = Move(game: 1, ply: 1, E2, E4);

                await board.ApplyServerMoveAsync(move);
                await board.ApplyServerMoveAsync(move);

                Assert.Equal(1, ShownMoves(board));
                Assert.Equal(PieceColor.White, PieceAt(board, E4)?.Color);
            });

        [Fact]
        public Task LocalGame_IgnoresServerMoves() =>
            WithBoardAsync(async board =>
            {
                board.Start(3, 0, currentGameNumber: null, GameSessionMode.Local);

                await board.ApplyServerMoveAsync(Move(game: 1, ply: 1, E2, E4));

                Assert.Equal(0, ShownMoves(board));
                Assert.NotNull(PieceAt(board, E2));

                board.FinishGame();   // stop the local clocks
            });

        [Fact]
        public Task StartOfNextGame_ResetsBoardAndSwitchesToNewGameNumber() =>
            WithBoardAsync(async board =>
            {
                board.Start(3, 0, currentGameNumber: 1, GameSessionMode.Online);
                await board.ApplyServerMoveAsync(Move(game: 1, ply: 1, E2, E4));
                Assert.Equal(1, ShownMoves(board));

                // Rematch: the same GameStarted, but with the next game number
                board.Start(3, 0, currentGameNumber: 2, GameSessionMode.Online);

                Assert.Equal(0, ShownMoves(board));
                Assert.NotNull(PieceAt(board, E2));
                Assert.Null(PieceAt(board, E4));

                // A late move of the previous game does not touch the new board...
                await board.ApplyServerMoveAsync(Move(game: 1, ply: 2, E7, E5));
                Assert.Equal(0, ShownMoves(board));

                // ...and the first move of the new game is applied from half-move 1
                await board.ApplyServerMoveAsync(Move(game: 2, ply: 1, D2, D4));
                Assert.Equal(1, ShownMoves(board));
                Assert.Equal(PieceColor.White, PieceAt(board, D4)?.Color);
            });

        // A snapshot replays through TryMove, so castling moves the rook too
        [Fact]
        public Task RestoreSnapshot_ReplaysCastling_WithRook() =>
            WithBoardAsync(board =>
            {
                // 1. e4 e5 2. Nf3 Nc6 3. Bc4 Bc5 4. O-O, as the moves would come from the server
                var server = new ChessGame();
                foreach (var (from, to) in new[]
                {
                    (E2, E4), (E7, E5),
                    (new Position(7, 6), new Position(5, 5)), (new Position(0, 1), new Position(2, 2)),
                    (new Position(7, 5), new Position(4, 2)), (new Position(0, 5), new Position(3, 2)),
                    (new Position(7, 4), new Position(7, 6))
                })
                    Assert.True(server.TryMove(from, to));

                var snapshot = new GameSnapshot(
                    "TESTROOM", new TimeControl(3, 0), server.Board.MoveHistory.ToArray(),
                    GameNumber: 1, GamePhase.Playing, Result: null, Clock: null);

                board.Start(3, 0, currentGameNumber: 1, GameSessionMode.Online);
                board.RestoreSnapshot(snapshot);

                Assert.Equal(PieceType.King, PieceAt(board, new Position(7, 6))?.Type);   // g1
                Assert.Equal(PieceType.Rook, PieceAt(board, new Position(7, 5))?.Type);   // f1
                Assert.Null(PieceAt(board, new Position(7, 7)));                          // h1 is empty
                Assert.Equal(7, ShownMoves(board));

                return Task.CompletedTask;
            });
    }
}
