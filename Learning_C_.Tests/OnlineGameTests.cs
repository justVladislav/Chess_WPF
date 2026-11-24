using Chess.Core.AppConstants;
using Chess.Core.Models;
using Chess.Server;
using Learning_C_.Models;
using Learning_C_.Tests.Support;

namespace Learning_C_.Tests
{
    // Сквозные тесты шага 3: настоящий сервер (в процессе тестов), настоящий
    // SignalR, два настоящих ChessConnectionService и две ChessBoardViewModel.
    // Здесь проверяется то, что не видно модульным тестам: имена сообщений
    // на сервере и клиенте совпадают, данные переживают сериализацию,
    // события приходят в поток UI, а отставшая доска догоняет сервер.
    [Collection(OnlineCollection.Name)]
    public class OnlineGameTests : IDisposable
    {
        private static readonly Position E2 = new(6, 4);
        private static readonly Position E4 = new(4, 4);
        private static readonly Position E7 = new(1, 4);
        private static readonly Position E5 = new(3, 4);
        private static readonly Position D2 = new(6, 3);
        private static readonly Position D4 = new(4, 3);
        private static readonly Position G1 = new(7, 6);
        private static readonly Position F3 = new(5, 5);

        private readonly ChessServerFixture _server;
        private readonly UiThread _ui = new();

        public OnlineGameTests(ChessServerFixture server)
        {
            _server = server;
        }

        public void Dispose() => _ui.Dispose();

        // Тело теста выполняется в потоке UI; партия уже запущена.
        private Task WithGameAsync(Func<OnlineGame, Task> test) =>
            _ui.RunAsync(async () =>
            {
                await using OnlineGame game =
                    await OnlineGame.StartAsync(_server, _ui);

                await test(game);
            });

        // Позиция, которую показывает доска игрока, одной строкой
        private static string Picture(TestClient client) =>
            string.Concat(client.Board.ChessBoardCells
                .OrderBy(c => c.Row)
                .ThenBy(c => c.Column)
                .Select(c => c.Piece is null
                    ? "."
                    : $"{c.Piece.Color.ToString()[0]}{c.Piece.Type.ToString()[0]}"));

        [Fact]
        public Task GameStarted_ReachesBothClients_WithGameNumberAndClock() =>
            WithGameAsync(game =>
            {
                foreach (TestClient client in new[] { game.White, game.Black })
                {
                    GameStartInfo start = Assert.Single(client.Starts);

                    Assert.Equal(1, start.GameNumber);
                    Assert.Equal(game.RoomId, start.Room.RoomId);
                    Assert.True(start.Room.IsStarted);
                    Assert.NotNull(start.Room.TimeControl);
                    Assert.Equal(3, start.Room.TimeControl.Minutes);
                    Assert.True(start.Clock.IsRunning);
                    Assert.Equal(PieceColor.White, start.Clock.ActivePlayer);
                }

                return Task.CompletedTask;
            });

        [Fact]
        public Task Move_ReachesBothClients_AsOneNumberedMessage() =>
            WithGameAsync(async game =>
            {
                Assert.True(await game.White.Connection.SendMoveAsync(game.RoomId, E2, E4));

                await _ui.WaitUntilAsync(
                    () => game.White.Moves.Count == 1 && game.Black.Moves.Count == 1,
                    "MoveApplied у обоих игроков");

                AppliedMove move = game.Black.Moves[0];

                Assert.Equal(1, move.GameNumber);
                Assert.Equal(1, move.Ply);
                Assert.Equal(E2, move.From);
                Assert.Equal(E4, move.To);
                Assert.Null(move.Result);

                // Часы пришли в том же сообщении
                Assert.True(move.Clock.IsRunning);
                Assert.Equal(PieceColor.Black, move.Clock.ActivePlayer);
                Assert.InRange(move.Clock.WhiteMilliseconds, 170_000, 180_000);
                Assert.InRange(move.Clock.BlackMilliseconds, 179_000, 180_000);

                // Оба игрока получили одно и то же сообщение
                Assert.Equal(move, game.White.Moves[0]);
            });

        [Fact]
        public Task Boards_StayIdentical_WhileMovesArriveInOrder() =>
            WithGameAsync(async game =>
            {
                Assert.True(await game.White.Connection.SendMoveAsync(game.RoomId, E2, E4));
                Assert.True(await game.Black.Connection.SendMoveAsync(game.RoomId, E7, E5));
                Assert.True(await game.White.Connection.SendMoveAsync(game.RoomId, G1, F3));

                await _ui.WaitUntilAsync(
                    () => game.White.ShownMoveCount == 3 && game.Black.ShownMoveCount == 3,
                    "три хода на обеих досках");

                Assert.Equal([1, 2, 3], game.Black.Moves.Select(m => m.Ply));

                Assert.Equal(Picture(game.White), Picture(game.Black));
                Assert.Equal(PieceType.Knight, game.Black.PieceAt(F3)?.Type);
                Assert.Equal(PieceColor.Black, game.White.PieceAt(E5)?.Color);
            });

        [Fact]
        public Task Board_ThatMissedMove_CatchesUpFromServerSnapshot() =>
            WithGameAsync(async game =>
            {
                // Ход 1 до доски чёрных «не дошёл»
                game.Black.LoseIncomingMoves = true;

                Assert.True(await game.White.Connection.SendMoveAsync(game.RoomId, E2, E4));

                await _ui.WaitUntilAsync(
                    () => game.Black.Moves.Count == 1 && game.White.ShownMoveCount == 1,
                    "ход 1 разослан");

                Assert.Equal(0, game.Black.ShownMoveCount);

                // Ход 2 приходит с Ply = 2, а на доске чёрных ходов ноль:
                // доска должна заметить пропуск и взять позицию у сервера.
                game.Black.LoseIncomingMoves = false;

                Assert.True(await game.Black.Connection.SendMoveAsync(game.RoomId, E7, E5));

                await _ui.WaitUntilAsync(
                    () => game.Black.ShownMoveCount == 2,
                    "доска чёрных догнала сервер по снимку");

                Assert.Null(game.Black.PieceAt(E2));
                Assert.Equal(PieceColor.White, game.Black.PieceAt(E4)?.Color);
                Assert.Null(game.Black.PieceAt(E7));
                Assert.Equal(PieceColor.Black, game.Black.PieceAt(E5)?.Color);

                await _ui.WaitUntilAsync(
                    () => game.White.ShownMoveCount == 2,
                    "ход 2 на доске белых");

                Assert.Equal(Picture(game.White), Picture(game.Black));

                // После восстановления партия продолжается как обычно
                Assert.True(await game.White.Connection.SendMoveAsync(game.RoomId, D2, D4));

                await _ui.WaitUntilAsync(
                    () => game.White.ShownMoveCount == 3 && game.Black.ShownMoveCount == 3,
                    "ход 3 на обеих досках");

                Assert.Equal(Picture(game.White), Picture(game.Black));
            });

        // Не проходит, пока восстановление по снимку не возвращает и часы
        // (план, шаг 3: «GameSnapshot дополнить ... снимком часов»).
        [Fact]      
        public Task Board_AfterResync_ShowsServerClock() =>
            WithGameAsync(async game =>
            {
                game.Black.LoseIncomingMoves = true;

                Assert.True(await game.White.Connection.SendMoveAsync(game.RoomId, E2, E4));
                Assert.True(await game.Black.Connection.SendMoveAsync(game.RoomId, E7, E5));

                await _ui.WaitUntilAsync(
                    () => game.Black.Moves.Count == 2,
                    "ходы 1 и 2 разосланы");

                game.Black.LoseIncomingMoves = false;

                // Полуход 3 сделали белые: теперь должны идти часы чёрных
                Assert.True(await game.White.Connection.SendMoveAsync(game.RoomId, G1, F3));

                await _ui.WaitUntilAsync(
                    () => game.Black.ShownMoveCount == 3,
                    "доска чёрных догнала сервер по снимку");

                await _ui.SettleAsync();

                ChessClock? clock = game.Black.Board.HistoryPanel.Clock;
                Assert.NotNull(clock);

                TimeSpan whiteBefore = clock.WhiteTime;
                TimeSpan blackBefore = clock.BlackTime;

                await _ui.WaitUntilAsync(
                    () => clock.WhiteTime != whiteBefore || clock.BlackTime != blackBefore,
                    "часы на доске чёрных идут");

                Assert.True(
                    clock.WhiteTime == whiteBefore,
                    "После восстановления по снимку на доске продолжают идти часы белых, " +
                    "хотя на сервере ход чёрных: позиция восстановлена, а часы — нет.");

                Assert.True(clock.BlackTime < blackBefore);
            });

        [Fact]
        public Task AllServerMessages_AreRaisedInThreadThatCreatedService() =>
            WithGameAsync(async game =>
            {
                TestClient white = game.White;
                TestClient black = game.Black;
                string roomId = game.RoomId;

                // Проходим по всем сообщениям, которые сервер сейчас умеет слать
                Assert.True(await white.Connection.SendMoveAsync(roomId, E2, E4));
                await _ui.WaitUntilAsync(() => white.Moves.Count == 1, "MoveApplied");

                Assert.True(await black.Connection.TryDrawAsync(roomId));
                await _ui.WaitUntilAsync(() => white.DrawOffers == 1, "DrawOffered у соперника");
                Assert.True(await white.Connection.TryDeclineDrawOnline(roomId));

                Assert.True(await black.Connection.TryResignAsync(roomId));
                await _ui.WaitUntilAsync(() => white.Results.Count == 1, "GameFinished");

                Assert.True(await black.Connection.TryOfferRematchAsync(roomId));
                await _ui.WaitUntilAsync(() => white.RematchOffers == 1, "RematchOffered у соперника");

                Assert.True(await white.Connection.TryAcceptRematchAsync(roomId));
                await _ui.WaitUntilAsync(() => white.Starts.Count == 2, "GameStarted реванша");

                // Каждое сообщение дошло до подписчика: имя в _connection.On(...)
                // совпало с именем метода IChessClient на сервере.
                string[] expected =
                [
                    nameof(IChessClient.RoomUpdated),
                    nameof(IChessClient.GameStarted),
                    nameof(IChessClient.MoveApplied),
                    nameof(IChessClient.DrawOffered),
                    nameof(IChessClient.GameFinished),
                    nameof(IChessClient.RematchOffered)
                ];

                Assert.All(expected, name =>
                    Assert.Contains(white.EventLog, e => e.Event == name));

                // Шаг 6, пункт 1: в поток UI события переносит сам сервис.
                // Подписчику не нужен ни Dispatcher, ни Application.
                Assert.All(white.EventLog, e =>
                    Assert.True(
                        e.ThreadId == _ui.ThreadId,
                        $"Событие {e.Event} поднято не в потоке UI"));
            });

        [Fact]
        public Task GameFinished_ReachesBothClients_WithWinnerAndReason() =>
            WithGameAsync(async game =>
            {
                Assert.True(await game.Black.Connection.TryResignAsync(game.RoomId));

                await _ui.WaitUntilAsync(
                    () => game.White.Results.Count == 1 && game.Black.Results.Count == 1,
                    "GameFinished у обоих игроков");

                var expected = new GameResult(PieceColor.White, GameEndReason.Resignation);

                Assert.Equal(expected, game.White.Results[0]);
                Assert.Equal(expected, game.Black.Results[0]);
            });

        [Fact]
        public Task Rematch_StartsGameTwoOnBothBoards_AndPlyRestarts() =>
            WithGameAsync(async game =>
            {
                string roomId = game.RoomId;

                // Партия 1: 1. e4, чёрные сдаются
                Assert.True(await game.White.Connection.SendMoveAsync(roomId, E2, E4));
                Assert.True(await game.Black.Connection.TryResignAsync(roomId));

                await _ui.WaitUntilAsync(
                    () => game.White.Results.Count == 1 && game.Black.Results.Count == 1,
                    "партия 1 окончена у обоих");

                // Чёрные предлагают реванш, белые принимают
                Assert.True(await game.Black.Connection.TryOfferRematchAsync(roomId));
                Assert.True(await game.White.Connection.TryAcceptRematchAsync(roomId));

                await _ui.WaitUntilAsync(
                    () => game.White.Starts.Count == 2 && game.Black.Starts.Count == 2,
                    "GameStarted реванша у обоих игроков");

                Assert.Equal(2, game.White.Starts[1].GameNumber);
                Assert.Equal(2, game.Black.Starts[1].GameNumber);

                // Обе доски начали с чистой позиции — и хост, и гость
                foreach (TestClient client in new[] { game.White, game.Black })
                {
                    Assert.Equal(0, client.ShownMoveCount);
                    Assert.NotNull(client.PieceAt(E2));
                    Assert.Null(client.PieceAt(E4));
                }

                // Партия 2: 1. d4 d5 применяется на обеих досках
                Assert.True(await game.White.Connection.SendMoveAsync(roomId, D2, D4));
                Assert.True(await game.Black.Connection.SendMoveAsync(
                    roomId, new Position(1, 3), new Position(3, 3)));

                await _ui.WaitUntilAsync(
                    () => game.White.ShownMoveCount == 2 && game.Black.ShownMoveCount == 2,
                    "ходы реванша на обеих досках");

                AppliedMove firstRematchMove = game.Black.Moves[^2];

                Assert.Equal(2, firstRematchMove.GameNumber);
                Assert.Equal(1, firstRematchMove.Ply);

                Assert.Equal(Picture(game.White), Picture(game.Black));
                Assert.Equal(PieceColor.White, game.Black.PieceAt(D4)?.Color);
                Assert.Null(game.Black.PieceAt(E4));
            });

        [Fact]
        public Task GameSnapshot_OverTheWire_CarriesGameNumberAndMoves() =>
            WithGameAsync(async game =>
            {
                Assert.True(await game.White.Connection.SendMoveAsync(game.RoomId, E2, E4));

                GameSnapshot? snapshot =
                    await game.Black.Connection.GetGameSnapshotAsync(game.RoomId);

                Assert.NotNull(snapshot);
                Assert.Equal(game.RoomId, snapshot.RoomId);
                Assert.Equal(1, snapshot.GameNumber);
                Assert.True(snapshot.IsStarted);

                ChessMoveRecord move = Assert.Single(snapshot.Moves);

                Assert.Equal(E2, move.From);
                Assert.Equal(E4, move.To);
                Assert.Equal(PieceType.Pawn, move.Piece);
                Assert.Equal(PieceColor.White, move.Color);
            });

        // ---------- A3: отказы доходят до предложившего ----------

        [Fact]
        public Task DrawDeclined_ReachesOfferer_AndShowsStatus() =>
            WithGameAsync(async game =>
            {
                // Тот же экземпляр, что живёт в MainWindowViewModel.Setup
                var blackSetup = new Learning_C_.ViewModels.GameSetupViewModel(game.Black.Connection);

                Assert.True(await game.Black.Connection.TryDrawAsync(game.RoomId));
                await _ui.WaitUntilAsync(() => game.White.DrawOffers == 1, "DrawOffered у белых");

                Assert.True(await game.White.Connection.TryDeclineDrawOnline(game.RoomId));
                await _ui.WaitUntilAsync(() => game.Black.DrawDeclines == 1, "DrawDeclined у чёрных");

                Assert.Equal(0, game.White.DrawDeclines);
                Assert.Contains("Declined a Draw", blackSetup.StatusText);
            });

        [Fact]
        public Task RematchDeclined_ReachesOfferer_AndShowsStatus() =>
            WithGameAsync(async game =>
            {
                var blackSetup = new Learning_C_.ViewModels.GameSetupViewModel(game.Black.Connection);

                Assert.True(await game.Black.Connection.TryResignAsync(game.RoomId));
                await _ui.WaitUntilAsync(() => game.White.Results.Count == 1, "GameFinished");

                Assert.True(await game.Black.Connection.TryOfferRematchAsync(game.RoomId));
                await _ui.WaitUntilAsync(() => game.White.RematchOffers == 1, "RematchOffered у белых");

                Assert.True(await game.White.Connection.TryDeclineRematchAsync(game.RoomId));
                await _ui.WaitUntilAsync(() => game.Black.RematchDeclines == 1, "RematchDeclined у чёрных");

                Assert.Equal(0, game.White.RematchDeclines);
                Assert.Contains("Declined a Rematch", blackSetup.StatusText);
            });

        [Fact]
        public Task RematchPressedByBoth_StartsGameTwoOnBothClients() =>
            WithGameAsync(async game =>
            {
                Assert.True(await game.Black.Connection.TryResignAsync(game.RoomId));
                await _ui.WaitUntilAsync(
                    () => game.White.Results.Count == 1 && game.Black.Results.Count == 1,
                    "GameFinished у обоих");

                Assert.True(await game.Black.Connection.TryOfferRematchAsync(game.RoomId));
                Assert.True(await game.White.Connection.TryOfferRematchAsync(game.RoomId));

                await _ui.WaitUntilAsync(
                    () => game.White.Starts.Count == 2 && game.Black.Starts.Count == 2,
                    "GameStarted реванша у обоих");

                Assert.Equal(2, game.White.Starts[1].GameNumber);
                Assert.Equal(2, game.Black.Starts[1].GameNumber);
            });

        [Fact]
        public Task NewGame_DeclinedThenAccepted_HostStartsGameTwoWithNewTime() =>
            WithGameAsync(async game =>
            {
                Assert.True(await game.Black.Connection.TryResignAsync(game.RoomId));
                await _ui.WaitUntilAsync(
                    () => game.White.Results.Count == 1 && game.Black.Results.Count == 1,
                    "GameFinished у обоих");

                // Отказ доходит до предложившего
                Assert.True(await game.Black.Connection.TryOfferNewGameAsync(game.RoomId));
                await _ui.WaitUntilAsync(() => game.White.NewGameOffers == 1, "NewGameOffered у белых");
                Assert.True(await game.White.Connection.TryDeclineNewGameAsync(game.RoomId));
                await _ui.WaitUntilAsync(() => game.Black.NewGameDeclines == 1, "NewGameDeclined у чёрных");

                // Второе предложение принято: оба в лобби, время сброшено
                Assert.True(await game.Black.Connection.TryOfferNewGameAsync(game.RoomId));
                await _ui.WaitUntilAsync(() => game.White.NewGameOffers == 2, "второе NewGameOffered");
                Assert.True(await game.White.Connection.TryAcceptNewGameAsync(game.RoomId));
                await _ui.WaitUntilAsync(
                    () => game.White.NewGameAccepts == 1 && game.Black.NewGameAccepts == 1,
                    "NewGameAccepted у обоих");

                Assert.Null(game.White.RoomUpdates[^1].TimeControl);
                Assert.Null(game.Black.RoomUpdates[^1].TimeControl);

                Assert.True(await game.White.Connection.ConfigureTimeAsync(
                    game.RoomId, GameMode.Rapid, 10, 5));
                Assert.True(await game.White.Connection.StartGameAsync(game.RoomId));
                await _ui.WaitUntilAsync(
                    () => game.White.Starts.Count == 2 && game.Black.Starts.Count == 2,
                    "GameStarted новой партии у обоих");

                Assert.Equal(2, game.Black.Starts[1].GameNumber);
                Assert.Equal(10, game.Black.Starts[1].Room.TimeControl!.Minutes);
            });
    }
}
