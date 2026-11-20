using Chess.Core.AppConstants;
using Chess.Core.Models;
using Learning_C_.Services;
using Learning_C_.Tests.Support;
using Learning_C_.ViewModels;

namespace Learning_C_.Tests
{
    // Окно результата строит тексты по GameEndReason.
    // Окон здесь нет: проверяется только GameResultViewModel.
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

    // Локальная партия: время считает клиент, сервера нет.
    public class LocalTimeoutTests : IDisposable
    {
        private static readonly Position E2 = new(6, 4);
        private static readonly Position E4 = new(4, 4);

        private readonly UiThread _ui = new();

        public void Dispose() => _ui.Dispose();

        // Соединение нужно конструктору ViewModel, но в локальной партии
        // оно не подключается, поэтому адрес не важен.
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

                // 0 минут: флаг белых падает на первом тике часов
                MainWindowViewModel vm = await StartLocalGameAsync(dialogs, minutes: 0);

                await _ui.WaitUntilAsync(
                    () => vm.ActualSessionState == GameSessionState.Finished,
                    "локальная партия закончилась по времени без участия игрока");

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

                // Ход сразу после старта: до первого тика таймера,
                // но время белых уже вышло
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

                await _ui.SettleAsync(500);   // несколько тиков часов

                Assert.Equal(GameSessionState.Playing, vm.ActualSessionState);
                Assert.Null(dialogs.ShownResult);

                vm.Board.Finish_Game();       // остановить часы
            });

        [Fact]
        public Task LocalRematch_OldClockDoesNotFinishNewGame() =>
            _ui.RunAsync(async () =>
            {
                var dialogs = new FakeDialogService();
                MainWindowViewModel vm = await StartLocalGameAsync(dialogs, minutes: 0);

                await _ui.WaitUntilAsync(
                    () => vm.ActualSessionState == GameSessionState.Finished,
                    "первая партия закончилась по времени");

                // Реванш с нормальным временем: часы первой партии
                // не должны завершить вторую
                vm.Setup.StartLocal(new TimeControl(1, 0));
                Assert.Equal(GameSessionState.Playing, vm.ActualSessionState);
                Assert.Null(dialogs.ShownResult);

                await _ui.SettleAsync(500);

                Assert.Equal(GameSessionState.Playing, vm.ActualSessionState);
                Assert.Null(dialogs.ShownResult);

                vm.Board.Finish_Game();
            });

        private static ChessCellViewModel Cell(ChessBoardViewModel board, Position at) =>
            board.ChessBoardCells.Single(c => c.Row == at.Row && c.Column == at.Column);
    }
}
