using System.Windows;
using Chess.Core.Models;
using Chess.Wpf.Services;
using Chess.Tests.Support;
using Chess.Wpf.ViewModels;

namespace Chess.Tests
{
    // ViewModels work without windows and without an
    // Application. Only the server, the connection service and ViewModels here;
    // ChessConnectionService moves events to the UI thread.
    [Collection(OnlineCollection.Name)]
    public class ViewModelWithoutWindowTests : IDisposable
    {
        private static readonly Position E2 = new(6, 4);
        private static readonly Position E4 = new(4, 4);

        private readonly ChessServerFixture _server;
        private readonly UiThread _ui = new();
        private readonly List<ChessConnectionService> _connections = new();

        public ViewModelWithoutWindowTests(ChessServerFixture server)
        {
            _server = server;
        }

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

        private ChessConnectionService NewConnection()
        {
            var connection = new ChessConnectionService(_server.HubUrl);

            _connections.Add(connection);
            return connection;
        }

        // The same path the user takes in the settings window:
        // the host creates a room, the guest joins, the host picks the time.
        private async Task PrepareRoomAsync(
            GameSetupViewModel host,
            GameSetupViewModel guest)
        {
            host.SelectedMode = GameSessionMode.Online;
            guest.SelectedMode = GameSessionMode.Online;

            await host.CreateRoomCommand.ExecuteAsync(null);
            Assert.True(host.RoomId is not null, $"Room not created: {host.StatusText}");

            guest.RoomIdInput = host.RoomId;
            await guest.JoinRoomCommand.ExecuteAsync(null);
            Assert.True(guest.RoomId == host.RoomId, $"Guest did not join: {guest.StatusText}");

            Assert.Equal(PieceColor.White, host.PlayerColor);
            Assert.Equal(PieceColor.Black, guest.PlayerColor);

            await _ui.WaitUntilAsync(
                () => host.HasBlack,
                "the host learned about the guest from RoomUpdated");

            Assert.True(await host.ConfigureTimeAsync(
                new GameSettings(GameMode.Blitz, new TimeControl(3, 0))));

            await _ui.WaitUntilAsync(
                () => host.CanStartGame && guest.IsTimeConfigured,
                "both players learned about the chosen time from RoomUpdated");
        }

        [Fact]        
        public Task GameSetupViewModel_FollowsServer_WithoutApplication() =>
            OnUiAsync(async () =>
            {
                // GameSetupViewModel is created in a test without an Application
                Assert.Null(Application.Current);

                var host = new GameSetupViewModel(NewConnection());
                var guest = new GameSetupViewModel(NewConnection());

                var hostGames = new List<int>();
                var guestGames = new List<int>();
                host.SessionReady += start => hostGames.Add(start.GameNumber);
                guest.SessionReady += start => guestGames.Add(start.GameNumber);


                await PrepareRoomAsync(host, guest);

                await host.StartGameCommand.ExecuteAsync(null);

                await _ui.WaitUntilAsync(
                    () => hostGames.Count == 1 && guestGames.Count == 1,
                    "first game SessionReady at both players");

                Assert.Equal([1], hostGames);
                Assert.Equal([1], guestGames);
                Assert.True(host.IsStarted);
                Assert.True(guest.IsStarted);
            });

        // The original bug: after a rematch the new game
        // started only at the host. Now the game number decides the start.
        [Fact]
        public Task GameSetupViewModel_Rematch_RaisesSessionReadyForBothPlayers() =>
            OnUiAsync(async () =>
            {
                ChessConnectionService hostConnection = NewConnection();
                ChessConnectionService guestConnection = NewConnection();

                var host = new GameSetupViewModel(hostConnection);
                var guest = new GameSetupViewModel(guestConnection);

                var hostGames = new List<int>();
                var guestGames = new List<int>();

                host.SessionReady += start => hostGames.Add(start.GameNumber);
                guest.SessionReady += start => guestGames.Add(start.GameNumber);


                await PrepareRoomAsync(host, guest);
                await host.StartGameCommand.ExecuteAsync(null);

                await _ui.WaitUntilAsync(
                    () => hostGames.Count == 1 && guestGames.Count == 1,
                    "first game SessionReady at both players");

                string roomId = host.RoomId!;

                // The guest resigns and offers a rematch, the host accepts
                Assert.True(await guestConnection.TryResignAsync(roomId));
                Assert.True(await guestConnection.TryOfferRematchAsync(roomId));
                Assert.True(await hostConnection.TryAcceptRematchAsync(roomId));

                await _ui.WaitUntilAsync(
                    () => hostGames.Count == 2 && guestGames.Count == 2,
                    "rematch SessionReady at both players, the host and the guest");

                Assert.Equal([1, 2], hostGames);
                Assert.Equal([1, 2], guestGames);
            });

        [Fact]
        public Task MainWindowViewModel_PlaysOnlineGame_WithoutWindow() =>
            OnUiAsync(async () =>
            {
                ChessConnectionService whiteConnection = NewConnection();
                ChessConnectionService blackConnection = NewConnection();

                var white = new MainWindowViewModel(whiteConnection, new FakeDialogService());
                var black = new MainWindowViewModel(blackConnection, new FakeDialogService());

                await PrepareRoomAsync(white.Setup, black.Setup);

                string roomId = white.Setup.RoomId!;

                // GameStarted: the ViewModel starts the board and moves to Playing itself
                await white.Setup.StartGameCommand.ExecuteAsync(null);

                await _ui.WaitUntilAsync(
                    () => white.ActualSessionState == GameSessionState.Playing &&
                          black.ActualSessionState == GameSessionState.Playing,
                    "both MainWindowViewModels moved to Playing on GameStarted");

                Assert.Equal(GameSessionMode.Online, white.Board.SessionMode);
                Assert.Equal(GameSessionMode.Online, black.Board.SessionMode);

                // MoveApplied: the ViewModel applies the server move to the board itself
                Assert.True(await whiteConnection.SendMoveAsync(roomId, E2, E4));

                await _ui.WaitUntilAsync(
                    () => white.Board.HistoryPanel.WhiteMoves.Count == 1 &&
                          black.Board.HistoryPanel.WhiteMoves.Count == 1,
                    "the server move is applied to both boards");

                // GameFinished: the ViewModel ends the game itself
                Assert.True(await blackConnection.TryResignAsync(roomId));

                await _ui.WaitUntilAsync(
                    () => white.ActualSessionState == GameSessionState.Finished &&
                          black.ActualSessionState == GameSessionState.Finished,
                    "both MainWindowViewModels moved to Finished on GameFinished");
            });

        [Fact]
        public Task LocalResign_WhiteResigns_BlackWins() =>
        OnUiAsync(async () =>
        {
            var dialogs = new FakeDialogService { WhoResignsAnswer = PieceColor.White };
            var vm = new MainWindowViewModel(NewConnection(), dialogs);

            vm.ShowSettings();
            Assert.True(dialogs.SettingsOpen);

            vm.Setup.SelectedMode = GameSessionMode.Local;
            await vm.ApplySettingsCommand.ExecuteAsync(
                new GameSettings(GameMode.Blitz, new TimeControl(3, 0)));

            Assert.Equal(GameSessionState.Playing, vm.ActualSessionState);
            Assert.False(dialogs.SettingsOpen);         

            await vm.OnResignRequested();

            Assert.Equal(GameSessionState.Finished, vm.ActualSessionState);
            Assert.Same(vm.GameResult, dialogs.ShownResult);
            Assert.Equal("Black Player Wins", vm.GameResult.WinnerTitle);
        });

    }
}
