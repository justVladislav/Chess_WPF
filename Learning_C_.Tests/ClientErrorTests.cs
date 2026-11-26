using Chess.Core.Models;
using Learning_C_.Tests.Support;
using Learning_C_.ViewModels;

namespace Learning_C_.Tests
{
    // Пакет D: ошибки клиента не роняют приложение и видны игроку.
    [Collection(OnlineCollection.Name)]
    public class ClientErrorTests : OnlineGameTestBase
    {
        public ClientErrorTests(ChessServerFixture server) : base(server) { }

        // D1: обработчик события сервера упал. Раньше это был async void —
        // исключение ушло бы в Dispatcher и закрыло приложение.
        [Fact]
        public Task FailingHandler_ShowsStatus_InsteadOfCrash() =>
            OnUiAsync(async () =>
            {
                var (white, black) = await StartGameAsync();

                white.Dialogs.OnConfirm = _ => throw new InvalidOperationException("dialog broke");

                Assert.True(await black.Connection.TryDrawAsync(white.Vm.Setup.RoomId!));

                // UiThread провалит ожидание, если исключение всё-таки дошло до Dispatcher
                await Ui.WaitUntilAsync(
                    () => white.Vm.Setup.StatusText == "Draw answer failed: dialog broke",
                    "ошибка обработчика видна в строке статуса");

                Assert.Equal([ConfirmRequest.DrawOffer], white.Dialogs.Confirms);
            });

        // D4: ход игрока не прошёл — раньше об этом знал только Debug
        [Theory]
        [InlineData(false, 3, "Move rejected by server")]   // e2–e5: сервер не принимает
        [InlineData(true, 4, "Move not sent: ")]            // e2–e4 без связи
        public Task OwnMoveFailure_IsShownInStatus(bool disconnect, int toRow, string expected) =>
            OnUiAsync(async () =>
            {
                var (white, _) = await StartGameAsync();
                ChessBoardViewModel board = white.Vm.Board;

                if (disconnect)
                    await white.Connection.DisconnectAsync();

                await board.MovePieceCommand.ExecuteAsync(new MoveRequest(Cell(board, 6, 4), Cell(board, toRow, 4)));

                Assert.StartsWith(expected, white.Vm.Setup.StatusText);
                Assert.Equal(PieceType.Pawn, Cell(board, 6, 4).Piece?.Type);   // доска не сдвинулась
            });

        private static ChessCellViewModel Cell(ChessBoardViewModel board, int row, int column) =>
            board.ChessBoardCells.Single(c => c.Row == row && c.Column == column);
    }
}
