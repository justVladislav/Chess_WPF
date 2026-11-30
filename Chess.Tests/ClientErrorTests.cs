using Chess.Core.Models;
using Chess.Tests.Support;
using Chess.Wpf.ViewModels;

namespace Chess.Tests
{
    // Client errors do not crash the app and are visible to the player.
    [Collection(OnlineCollection.Name)]
    public class ClientErrorTests : OnlineGameTestBase
    {
        public ClientErrorTests(ChessServerFixture server) : base(server) { }

        // A handler of a server event failed. It used to be async void,
        // so the exception would reach the Dispatcher and close the app.
        [Fact]
        public Task FailingHandler_ShowsStatus_InsteadOfCrash() =>
            OnUiAsync(async () =>
            {
                var (white, black) = await StartGameAsync();

                white.Dialogs.OnConfirm = _ => throw new InvalidOperationException("dialog broke");

                Assert.True(await black.Connection.TryDrawAsync(white.Vm.Setup.RoomId!));

                // UiThread fails the wait if the exception did reach the Dispatcher
                await Ui.WaitUntilAsync(
                    () => white.Vm.Setup.StatusText == "Draw answer failed: dialog broke",
                    "the handler error is shown in the status line");

                Assert.Equal([ConfirmRequest.DrawOffer], white.Dialogs.Confirms);
            });

        // The player's move did not go through: it used to be visible only in Debug output
        [Theory]
        [InlineData(false, 3, "Move rejected by server")]   // e2–e5: the server rejects it
        [InlineData(true, 4, "Move not sent: ")]            // e2–e4 without a connection
        public Task OwnMoveFailure_IsShownInStatus(bool disconnect, int toRow, string expected) =>
            OnUiAsync(async () =>
            {
                var (white, _) = await StartGameAsync();
                ChessBoardViewModel board = white.Vm.Board;

                if (disconnect)
                    await white.Connection.DisconnectAsync();

                await board.MovePieceCommand.ExecuteAsync(new MoveRequest(Cell(board, 6, 4), Cell(board, toRow, 4)));

                Assert.StartsWith(expected, white.Vm.Setup.StatusText);
                Assert.Equal(PieceType.Pawn, Cell(board, 6, 4).Piece?.Type);   // the board did not change
            });

        private static ChessCellViewModel Cell(ChessBoardViewModel board, int row, int column) =>
            board.ChessBoardCells.Single(c => c.Row == row && c.Column == column);
    }
}
