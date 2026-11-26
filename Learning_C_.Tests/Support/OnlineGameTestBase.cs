using Chess.Core.AppConstants;
using Chess.Core.Models;
using Learning_C_.Services;
using Learning_C_.ViewModels;

namespace Learning_C_.Tests.Support
{
    // Игрок без окон: ViewModel, подставные диалоги и настоящее соединение
    public sealed record OnlinePlayer(
        MainWindowViewModel Vm,
        FakeDialogService Dialogs,
        ChessConnectionService Connection);

    // Общая подготовка сквозных тестов MainWindowViewModel: настоящий сервер,
    // поток UI и онлайн-партия 3+0, начатая так же, как в окне настроек.
    // Наследник ставит [Collection(OnlineCollection.Name)].
    public abstract class OnlineGameTestBase : IDisposable
    {
        protected ChessServerFixture Server { get; }
        protected UiThread Ui { get; } = new();
        private readonly List<ChessConnectionService> _connections = new();

        protected OnlineGameTestBase(ChessServerFixture server) => Server = server;

        public void Dispose() => Ui.Dispose();

        protected Task OnUiAsync(Func<Task> test) =>
            Ui.RunAsync(async () =>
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

        protected OnlinePlayer NewPlayer()
        {
            var connection = new ChessConnectionService(Server.HubUrl);
            _connections.Add(connection);

            var dialogs = new FakeDialogService();
            return new OnlinePlayer(new MainWindowViewModel(connection, dialogs), dialogs, connection);
        }

        // Онлайн-партия 3+0 идёт у обоих игроков
        protected async Task<(OnlinePlayer White, OnlinePlayer Black)> StartGameAsync()
        {
            OnlinePlayer white = NewPlayer();
            OnlinePlayer black = NewPlayer();

            white.Vm.Setup.SelectedMode = GameSessionMode.Online;
            black.Vm.Setup.SelectedMode = GameSessionMode.Online;

            await white.Vm.Setup.CreateRoomCommand.ExecuteAsync(null);
            black.Vm.Setup.RoomIdInput = white.Vm.Setup.RoomId!;
            await black.Vm.Setup.JoinRoomCommand.ExecuteAsync(null);

            await Ui.WaitUntilAsync(() => white.Vm.Setup.HasBlack, "хост увидел гостя");

            Assert.True(await white.Vm.Setup.ConfigureTimeAsync(
                new GameSettings(GameMode.Blitz, new TimeControl(3, 0))));

            await Ui.WaitUntilAsync(() => white.Vm.Setup.CanStartGame, "время выбрано");
            await white.Vm.Setup.StartGameCommand.ExecuteAsync(null);

            await Ui.WaitUntilAsync(
                () => white.Vm.ActualSessionState == GameSessionState.Playing &&
                      black.Vm.ActualSessionState == GameSessionState.Playing,
                "партия началась у обоих");

            return (white, black);
        }
    }
}
