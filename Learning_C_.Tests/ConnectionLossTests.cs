using Chess.Core.AppConstants;
using Chess.Core.Models;
using Learning_C_.Services;
using Learning_C_.Tests.Support;
using Learning_C_.ViewModels;

namespace Learning_C_.Tests
{
    // A5: окончательный обрыв связи. Ждать, пока автопереподключение
    // исчерпает попытки (0, 2, 10, 30 с), тест не может: соединение
    // закрываем сами и вызываем тот же обработчик, что и ConnectionClosed.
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

                // Белые без связи; GameFinished о сдаче чёрных до них не дойдёт
                await white.Connection.DisconnectAsync();
                Assert.True(await black.Connection.TryResignAsync(roomId));

                await white.Vm.OnConnectionClosedAsync();   // ConfirmAnswer = true → Rejoin

                Assert.Equal([ConfirmRequest.ConnectionClosed], white.Dialogs.Confirms);

                // Reconnected → ResyncAsync → снимок с результатом
                await Ui.WaitUntilAsync(
                    () => white.Vm.ActualSessionState == GameSessionState.Finished,
                    "белые узнали о сдаче из снимка после Rejoin");

                Assert.False(white.Vm.Board.IsOffline);     // Reconnected снял блокировку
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

                board.IsOffline = true;                  // так делает ConnectionLost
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
                Server.Rooms.DeleteRoom(roomId);        // так делает ClockWatcher

                await white.Vm.OnConnectionClosedAsync();

                Assert.Equal(
                    [ConfirmRequest.ConnectionClosed, ConfirmRequest.RoomLost],
                    white.Dialogs.Confirms);

                Assert.True(white.Dialogs.SettingsOpen);
                Assert.Equal(GameSessionState.Setup, white.Vm.ActualSessionState);
                Assert.Null(white.Connection.CurrentRoomId);
                Assert.Null(white.Vm.Setup.RoomId);
                Assert.Null(RoomSessionStore.Load(roomId, PieceColor.White));   // токен мёртвой комнаты удалён

                // Настройки снова рабочие: можно создать новую комнату
                await white.Vm.Setup.CreateRoomCommand.ExecuteAsync(null);
                Assert.NotNull(white.Vm.Setup.RoomId);
                Assert.NotEqual(roomId, white.Vm.Setup.RoomId);
            });
    }
}
