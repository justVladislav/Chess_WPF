using Chess.Core.Models;
using Chess.Wpf.Services;
using Chess.Tests.Support;
using Chess.Wpf.ViewModels;

namespace Chess.Tests
{
    // Final connection loss. The test cannot wait until auto-reconnect
    // runs out of retries (0, 2, 10, 30 s): it closes the connection
    // itself and calls the same handler as ConnectionClosed.
    [Collection(OnlineCollection.Name)]
    public class ConnectionLossTests : OnlineGameTestBase
    {
        public ConnectionLossTests(ChessServerFixture server) : base(server) { }

        [Fact]
        public Task Rejoin_ReturnsSeat_AndCatchesUpWhatWasMissed() =>
            OnUiAsync(async () =>
            {
                var (white, black) = await StartGameAsync();
                string roomId = white.Vm.Setup.RoomId!;

                // White is offline; GameFinished about Black's resignation will not reach them
                await white.Connection.DisconnectAsync();
                Assert.True(await black.Connection.TryResignAsync(roomId));

                await white.Vm.OnConnectionClosedAsync();   // ConfirmAnswer = true → Rejoin

                Assert.Equal([ConfirmRequest.ConnectionClosed], white.Dialogs.Confirms);

                // Reconnected → ResyncAsync → snapshot with the result
                await Ui.WaitUntilAsync(
                    () => white.Vm.ActualSessionState == GameSessionState.Finished,
                    "White learned about the resignation from the snapshot after Rejoin");

                Assert.False(white.Vm.Board.IsOffline);     // Reconnected cleared the offline state
                Assert.Equal("White Player Wins", white.Vm.GameResult.WinnerTitle);
                Assert.Equal(roomId, white.Connection.CurrentRoomId);
            });

        [Fact]
        public Task OfflineBoard_IgnoresClicks() =>
            OnUiAsync(async () =>
            {
                var (white, _) = await StartGameAsync();
                ChessBoardViewModel board = white.Vm.Board;
                ChessCellViewModel e2 = board.ChessBoardCells.Single(c => c.Row == 6 && c.Column == 4);

                board.IsOffline = true;                  // as ConnectionLost does
                await board.SelectCellCommand.ExecuteAsync(e2);
                Assert.False(e2.IsSelected);

                board.IsOffline = false;
                await board.SelectCellCommand.ExecuteAsync(e2);
                Assert.True(e2.IsSelected);
            });

        [Fact]
        public Task Declined_ExitsWithoutReconnecting() =>
            OnUiAsync(async () =>
            {
                var (white, _) = await StartGameAsync();
                white.Dialogs.ConfirmAnswer = false;

                await white.Connection.DisconnectAsync();
                await white.Vm.OnConnectionClosedAsync();

                Assert.Equal([ConfirmRequest.ConnectionClosed], white.Dialogs.Confirms);
                Assert.True(white.Dialogs.Exited);
                Assert.True(white.Vm.Board.IsOffline);
                Assert.Equal(GameSessionState.Playing, white.Vm.ActualSessionState);
            });

        [Fact]
        public Task RoomDeleted_ShowsRoomLost_AndReturnsToSettings() =>
            OnUiAsync(async () =>
            {
                var (white, _) = await StartGameAsync();
                string roomId = white.Vm.Setup.RoomId!;

                Assert.NotNull(RoomSessionStore.Load(roomId, PieceColor.White));

                await white.Connection.DisconnectAsync();
                Server.Rooms.DeleteRoom(roomId);        // as ClockWatcher does

                await white.Vm.OnConnectionClosedAsync();

                Assert.Equal(
                    [ConfirmRequest.ConnectionClosed, ConfirmRequest.RoomLost],
                    white.Dialogs.Confirms);

                Assert.True(white.Dialogs.SettingsOpen);
                Assert.Equal(GameSessionState.Setup, white.Vm.ActualSessionState);
                Assert.Null(white.Connection.CurrentRoomId);
                Assert.Null(white.Vm.Setup.RoomId);
                Assert.Null(RoomSessionStore.Load(roomId, PieceColor.White));   // the dead room's token is deleted

                // The settings work again: a new room can be created
                await white.Vm.Setup.CreateRoomCommand.ExecuteAsync(null);
                Assert.NotNull(white.Vm.Setup.RoomId);
                Assert.NotEqual(roomId, white.Vm.Setup.RoomId);
            });
    }
}
