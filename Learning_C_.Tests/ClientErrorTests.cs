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
    }
}
