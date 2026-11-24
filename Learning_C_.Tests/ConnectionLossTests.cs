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
    public class ConnectionLossTests : IDisposable
    {
        private readonly ChessServerFixture _server;
        private readonly UiThread _ui = new();
        private readonly List<ChessConnectionService> _connections = new();

        public ConnectionLossTests(ChessServerFixture server) => _server = server;

        public void Dispose() => _ui.Dispose();

        private Task OnUiAsync(Func<Task> test) =>
            _ui.RunAsync(async () =>
            {
                try
                {
                    await test();
                }
                finally
                {
                    foreach (ChessConnectionService connection in _connections)
                    {
                        SessionFiles.DeleteFor(connection);
                        await connection.DisposeAsync();
                    }
                }
            });

        private sealed record Player(
            MainWindowViewModel Vm,
            FakeDialogService Dialogs,
            ChessConnectionService Connection);

        private Player NewPlayer()
        {
            var connection = new ChessConnectionService(_server.HubUrl);
            _connections.Add(connection);

            var dialogs = new FakeDialogService();
            return new Player(new MainWindowViewModel(connection, dialogs), dialogs, connection);
        }

        // Онлайн-партия 3+0 идёт у обоих игроков
        private async Task<(Player White, Player Black)> StartGameAsync()
        {
            Player white = NewPlayer();
            Player black = NewPlayer();

            white.Vm.Setup.SelectedMode = GameSessionMode.Online;
            black.Vm.Setup.SelectedMode = GameSessionMode.Online;

            await white.Vm.Setup.CreateRoomCommand.ExecuteAsync(null);
            black.Vm.Setup.RoomIdInput = white.Vm.Setup.RoomId!;
            await black.Vm.Setup.JoinRoomCommand.ExecuteAsync(null);

            await _ui.WaitUntilAsync(() => white.Vm.Setup.HasBlack, "хост увидел гостя");

            Assert.True(await white.Vm.Setup.ConfigureTimeAsync(
                new GameSettings(GameMode.Blitz, new TimeControl(3, 0))));

            await _ui.WaitUntilAsync(() => white.Vm.Setup.CanStartGame, "время выбрано");
            await white.Vm.Setup.StartGameCommand.ExecuteAsync(null);

            await _ui.WaitUntilAsync(
                () => white.Vm.ActualSessionState == GameSessionState.Playing &&
                      black.Vm.ActualSessionState == GameSessionState.Playing,
                "партия началась у обоих");

            return (white, black);
        }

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
                await _ui.WaitUntilAsync(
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
                _server.Rooms.DeleteRoom(roomId);        // так делает ClockWatcher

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
