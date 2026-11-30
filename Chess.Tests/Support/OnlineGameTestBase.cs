using Chess.Core.Models;
using Chess.Wpf.Services;
using Chess.Wpf.ViewModels;

namespace Chess.Tests.Support
{
    // A player without windows: ViewModel, fake dialogs and a real connection
    public sealed record OnlinePlayer(
        MainWindowViewModel Vm,
        FakeDialogService Dialogs,
        ChessConnectionService Connection);

    // Shared setup of end-to-end MainWindowViewModel tests: a real server,
    // a UI thread and a 3+0 online game started the same way as in the settings window.
    // A derived class adds [Collection(OnlineCollection.Name)].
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

        // A 3+0 online game is running for both players
        protected async Task<(OnlinePlayer White, OnlinePlayer Black)> StartGameAsync()
        {
            OnlinePlayer white = NewPlayer();
            OnlinePlayer black = NewPlayer();

            white.Vm.Setup.SelectedMode = GameSessionMode.Online;
            black.Vm.Setup.SelectedMode = GameSessionMode.Online;

            await white.Vm.Setup.CreateRoomCommand.ExecuteAsync(null);
            black.Vm.Setup.RoomIdInput = white.Vm.Setup.RoomId!;
            await black.Vm.Setup.JoinRoomCommand.ExecuteAsync(null);

            await Ui.WaitUntilAsync(() => white.Vm.Setup.HasBlack, "the host saw the guest");

            Assert.True(await white.Vm.Setup.ConfigureTimeAsync(
                new GameSettings(GameMode.Blitz, new TimeControl(3, 0))));

            await Ui.WaitUntilAsync(() => white.Vm.Setup.CanStartGame, "time chosen");
            await white.Vm.Setup.StartGameCommand.ExecuteAsync(null);

            await Ui.WaitUntilAsync(
                () => white.Vm.ActualSessionState == GameSessionState.Playing &&
                      black.Vm.ActualSessionState == GameSessionState.Playing,
                "the game started for both");

            return (white, black);
        }
    }
}
