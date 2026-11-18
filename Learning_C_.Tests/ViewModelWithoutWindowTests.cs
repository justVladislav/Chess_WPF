using System.Windows;
using Chess.Core.AppConstants;
using Chess.Core.Models;
using Learning_C_.Services;
using Learning_C_.Tests.Support;
using Learning_C_.ViewModels;

namespace Learning_C_.Tests
{
    // Цель шага 6: «ViewModel вместо code-behind». Эти тесты описывают
    // состояние ПОСЛЕ шага и до его завершения не проходят — поэтому помечены
    // категорией Pending. Запуск без них:
    //     dotnet test --filter "Category!=Pending"
    //
    // Окна и Application здесь нет: только сервер, сервис соединения и ViewModel.
    // Что нужно, чтобы тесты прошли:
    //  1) пункт 1 шага 6 — из ViewModel убраны Application.Current.Dispatcher
    //     (в поток UI события уже переносит ChessConnectionService);
    //  2) пункт 2 шага 6 — MainWindowViewModel сама подписывается на события
    //     соединения и ведёт состояние сессии, без MainWindow.xaml.cs.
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

        // Тот же путь, что проходит пользователь в окне настроек:
        // хост создаёт комнату, гость входит, хост выбирает время.
        private async Task PrepareRoomAsync(
            GameSetupViewModel host,
            GameSetupViewModel guest)
        {
            host.SelectedMode = GameSessionMode.Online;
            guest.SelectedMode = GameSessionMode.Online;

            await host.CreateRoomCommand.ExecuteAsync(null);
            Assert.True(host.RoomId is not null, $"Комната не создана: {host.StatusText}");

            guest.RoomIdInput = host.RoomId;
            await guest.JoinRoomCommand.ExecuteAsync(null);
            Assert.True(guest.RoomId == host.RoomId, $"Гость не вошёл: {guest.StatusText}");

            Assert.Equal(PieceColor.White, host.PlayerColor);
            Assert.Equal(PieceColor.Black, guest.PlayerColor);

            await _ui.WaitUntilAsync(
                () => host.HasBlack,
                "хост узнал о госте из RoomUpdated");

            Assert.True(await host.ConfigureTimeAsync(
                new GameSettings(GameMode.Blitz, new TimeControl(3, 0))));

            await _ui.WaitUntilAsync(
                () => host.CanStartGame && guest.IsTimeConfigured,
                "оба игрока узнали о выбранном времени из RoomUpdated");
        }

        [Fact]        
        public Task GameSetupViewModel_FollowsServer_WithoutApplication() =>
            OnUiAsync(async () =>
            {
                // Условие шага 6: «GameSetupViewModel создаётся в тесте без Application»
                Assert.Null(Application.Current);

                var host = new GameSetupViewModel(NewConnection());
                var guest = new GameSetupViewModel(NewConnection());

                var hostGames = new List<int>();
                var guestGames = new List<int>();
                // стало
                host.SessionReady += start => hostGames.Add(start.GameNumber);
                guest.SessionReady += start => guestGames.Add(start.GameNumber);


                await PrepareRoomAsync(host, guest);

                await host.StartGameCommand.ExecuteAsync(null);

                await _ui.WaitUntilAsync(
                    () => hostGames.Count == 1 && guestGames.Count == 1,
                    "SessionReady первой партии у обоих игроков");

                Assert.Equal([1], hostGames);
                Assert.Equal([1], guestGames);
                Assert.True(host.IsStarted);
                Assert.True(guest.IsStarted);
            });

        // Исходная ошибка из раздела 2 плана: после реванша новая партия
        // начиналась только у хоста. Теперь старт определяет номер партии.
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

                // стало
                host.SessionReady += start => hostGames.Add(start.GameNumber);
                guest.SessionReady += start => guestGames.Add(start.GameNumber);


                await PrepareRoomAsync(host, guest);
                await host.StartGameCommand.ExecuteAsync(null);

                await _ui.WaitUntilAsync(
                    () => hostGames.Count == 1 && guestGames.Count == 1,
                    "SessionReady первой партии у обоих игроков");

                string roomId = host.RoomId!;

                // Гость сдаётся и предлагает реванш, хост принимает
                Assert.True(await guestConnection.TryResignAsync(roomId));
                Assert.True(await guestConnection.TryOfferRematchAsync(roomId));
                Assert.True(await hostConnection.TryAcceptRematchAsync(roomId));

                await _ui.WaitUntilAsync(
                    () => hostGames.Count == 2 && guestGames.Count == 2,
                    "SessionReady реванша у обоих игроков — и у хоста, и у гостя");

                Assert.Equal([1, 2], hostGames);
                Assert.Equal([1, 2], guestGames);
            });

        [Fact]
        [Trait("Category", "Pending")]
        public Task MainWindowViewModel_PlaysOnlineGame_WithoutWindow() =>
            OnUiAsync(async () =>
            {
                ChessConnectionService whiteConnection = NewConnection();
                ChessConnectionService blackConnection = NewConnection();

                var white = new MainWindowViewModel(whiteConnection, new FakeDialogService());
                var black = new MainWindowViewModel(blackConnection, new FakeDialogService());

                await PrepareRoomAsync(white.Setup, black.Setup);

                string roomId = white.Setup.RoomId!;

                // GameStarted: ViewModel сама запускает доску и переходит в Playing
                await white.Setup.StartGameCommand.ExecuteAsync(null);

                await _ui.WaitUntilAsync(
                    () => white.ActualSessionState == GameSessionState.Playing &&
                          black.ActualSessionState == GameSessionState.Playing,
                    "обе MainWindowViewModel перешли в Playing по GameStarted. " +
                    "Сейчас доску запускает MainWindow.OnSessionReady — " +
                    "эта логика должна переехать во ViewModel (шаг 6, пункт 2)");

                Assert.Equal(GameSessionMode.Online, white.Board.SessionMode);
                Assert.Equal(GameSessionMode.Online, black.Board.SessionMode);

                // MoveApplied: ViewModel сама применяет ход сервера к доске
                Assert.True(await whiteConnection.SendMoveAsync(roomId, E2, E4));

                await _ui.WaitUntilAsync(
                    () => white.Board.HistoryPanel.WhiteMoves.Count == 1 &&
                          black.Board.HistoryPanel.WhiteMoves.Count == 1,
                    "ход сервера применён к обеим доскам. " +
                    "Сейчас на MoveApplied подписано окно, а не ViewModel");

                // GameFinished: ViewModel сама завершает партию
                Assert.True(await blackConnection.TryResignAsync(roomId));

                await _ui.WaitUntilAsync(
                    () => white.ActualSessionState == GameSessionState.Finished &&
                          black.ActualSessionState == GameSessionState.Finished,
                    "обе MainWindowViewModel перешли в Finished по GameFinished");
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
