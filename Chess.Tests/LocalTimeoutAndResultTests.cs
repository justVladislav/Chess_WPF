using Chess.Core.Models;
using Chess.Wpf.Services;
using Chess.Tests.Support;
using Chess.Wpf.ViewModels;

namespace Chess.Tests
{
    // The result window builds its texts from GameEndReason.
    // No windows here: only GameResultViewModel is checked.
    public class GameResultViewModelTests
    {
        [Theory]
        [InlineData(PieceColor.White, GameEndReason.Checkmate, "White Player Wins", "by Checkmate")]
        [InlineData(PieceColor.Black, GameEndReason.Resignation, "Black Player Wins", "White Resigned")]
        [InlineData(PieceColor.White, GameEndReason.Timeout, "White Player Wins", "Black Ran Out of Time")]
        [InlineData(PieceColor.Black, GameEndReason.Timeout, "Black Player Wins", "White Ran Out of Time")]
        [InlineData(null, GameEndReason.Stalemate, "Draw", "by Stalemate")]
        [InlineData(null, GameEndReason.DrawAgreement, "Draw", "by Agreement")]
        public void Apply_BuildsTitleAndDescriptionFromReason(
            PieceColor? winner,
            GameEndReason reason,
            string title,
            string description)
        {
            var vm = new GameResultViewModel();

            vm.Apply(new GameResult(winner, reason));

            Assert.Equal(title, vm.WinnerTitle);
            Assert.Equal(description, vm.Description);
            Assert.Equal(winner is null, vm.IsDraw);
            Assert.Equal(reason, vm.Reason);
        }

        [Fact]
        public void Apply_SecondResult_ReplacesTextsOfFirst()
        {
            var vm = new GameResultViewModel();

            vm.Apply(new GameResult(PieceColor.White, GameEndReason.Timeout));
            vm.Apply(new GameResult(null, GameEndReason.DrawAgreement));

            Assert.Equal("Draw", vm.WinnerTitle);
            Assert.Equal("by Agreement", vm.Description);
            Assert.True(vm.IsDraw);
        }
    }

    // Local game: the client keeps time, no server.
    public class LocalTimeoutTests : IDisposable
    {
        private static readonly Position E2 = new(6, 4);
        private static readonly Position E4 = new(4, 4);

        private readonly UiThread _ui = new();

        public void Dispose() => _ui.Dispose();

        // The ViewModel constructor needs a connection, but in a local game
        // it never connects, so the address does not matter.
        private static ChessConnectionService OfflineConnection() =>
            new("http://localhost:1/chess");

        private static async Task<MainWindowViewModel> StartLocalGameAsync(
            FakeDialogService dialogs,
            int minutes)
        {
            var vm = new MainWindowViewModel(OfflineConnection(), dialogs);

            vm.ShowSettings();
            vm.Setup.SelectedMode = GameSessionMode.Local;

            await vm.ApplySettingsCommand.ExecuteAsync(
                new GameSettings(GameMode.Bullet, new TimeControl(minutes, 0)));

            Assert.Equal(GameSessionState.Playing, vm.ActualSessionState);
            return vm;
        }

        [Fact]
        public Task LocalGame_WhiteFlagFalls_BlackWinsOnTime() =>
            _ui.RunAsync(async () =>
            {
                var dialogs = new FakeDialogService();

                // 0 minutes: White's flag falls on the first clock tick
                MainWindowViewModel vm = await StartLocalGameAsync(dialogs, minutes: 0);

                await _ui.WaitUntilAsync(
                    () => vm.ActualSessionState == GameSessionState.Finished,
                    "the local game ended on time without player action");

                Assert.Same(vm.GameResult, dialogs.ShownResult);
                Assert.Equal(GameEndReason.Timeout, vm.GameResult.Reason);
                Assert.Equal("Black Player Wins", vm.GameResult.WinnerTitle);
                Assert.Equal("White Ran Out of Time", vm.GameResult.Description);
                Assert.Equal(TimeSpan.Zero, vm.Board.HistoryPanel.Clock!.WhiteTime);
            });

        [Fact]
        public Task LocalGame_MoveAfterFlagFell_IsNotApplied() =>
            _ui.RunAsync(async () =>
            {
                var dialogs = new FakeDialogService();
                MainWindowViewModel vm = await StartLocalGameAsync(dialogs, minutes: 0);

                // A move right after the start: before the first timer tick,
                // but White's time is already up
                ChessCellViewModel from = Cell(vm.Board, E2);
                ChessCellViewModel to = Cell(vm.Board, E4);

                await vm.Board.MovePieceCommand.ExecuteAsync(new MoveRequest(from, to));

                Assert.Equal(GameSessionState.Finished, vm.ActualSessionState);
                Assert.Equal(GameEndReason.Timeout, vm.GameResult.Reason);
                Assert.Empty(vm.Board.HistoryPanel.WhiteMoves);
                Assert.NotNull(from.Piece);
                Assert.Null(to.Piece);
            });

        [Fact]
        public Task LocalGame_WithTimeLeft_DoesNotFinishOnItsOwn() =>
            _ui.RunAsync(async () =>
            {
                var dialogs = new FakeDialogService();
                MainWindowViewModel vm = await StartLocalGameAsync(dialogs, minutes: 1);

                await _ui.SettleAsync(500);   // a few clock ticks

                Assert.Equal(GameSessionState.Playing, vm.ActualSessionState);
                Assert.Null(dialogs.ShownResult);

                vm.Board.FinishGame();       // stop the clocks
            });

        [Fact]
        public Task LocalRematch_OldClockDoesNotFinishNewGame() =>
            _ui.RunAsync(async () =>
            {
                var dialogs = new FakeDialogService();
                MainWindowViewModel vm = await StartLocalGameAsync(dialogs, minutes: 0);

                await _ui.WaitUntilAsync(
                    () => vm.ActualSessionState == GameSessionState.Finished,
                    "the first game ended on time");

                // A rematch with normal time: the first game's clock
                // must not end the second one
                vm.Setup.StartLocal(new TimeControl(1, 0));
                Assert.Equal(GameSessionState.Playing, vm.ActualSessionState);
                Assert.Null(dialogs.ShownResult);

                await _ui.SettleAsync(500);

                Assert.Equal(GameSessionState.Playing, vm.ActualSessionState);
                Assert.Null(dialogs.ShownResult);

                vm.Board.FinishGame();
            });

        private static ChessCellViewModel Cell(ChessBoardViewModel board, Position at) =>
            board.ChessBoardCells.Single(c => c.Row == at.Row && c.Column == at.Column);
    }
}
