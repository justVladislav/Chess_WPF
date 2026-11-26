using Learning_C_.Tests.Support;
using Learning_C_.ViewModels;

namespace Learning_C_.Tests
{
    // D2: вместо зашитых «Ilya» и «Vladislav» — имена по режиму партии
    [Collection(OnlineCollection.Name)]
    public class PlayerNamesTests : OnlineGameTestBase
    {
        public PlayerNamesTests(ChessServerFixture server) : base(server) { }

        [Fact]
        public Task Online_EachPlayerSeesYouOnOwnSide() =>
            OnUiAsync(async () =>
            {
                var (white, black) = await StartGameAsync();

                Assert.Equal("You", white.Vm.Board.HistoryPanel.WhitePlayer?.Name);
                Assert.Equal("Opponent", white.Vm.Board.HistoryPanel.BlackPlayer?.Name);

                Assert.Equal("Opponent", black.Vm.Board.HistoryPanel.WhitePlayer?.Name);
                Assert.Equal("You", black.Vm.Board.HistoryPanel.BlackPlayer?.Name);
            });

        [Fact]
        public Task Local_NamesAreColors() =>
            OnUiAsync(() =>
            {
                var board = NewPlayer().Vm.Board;

                board.Start(3, 0, currentGameNumber: null, GameSessionMode.Local);

                Assert.Equal("White", board.HistoryPanel.WhitePlayer?.Name);
                Assert.Equal("Black", board.HistoryPanel.BlackPlayer?.Name);
                return Task.CompletedTask;
            });
    }
}
