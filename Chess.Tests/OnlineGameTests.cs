using Chess.Core.Models;
using Chess.Server;
using Chess.Wpf.Models;
using Chess.Tests.Support;

namespace Chess.Tests
{
    // End-to-end tests: a real server (inside the test process), real
    // SignalR, two real ChessConnectionServices and two ChessBoardViewModels.
    // They check what unit tests cannot see: message names match
    // on the server and the client, data survives serialization,
    // events arrive on the UI thread, and a board that fell behind catches up.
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

        // The test body runs on the UI thread; the game is already started.
        private Task WithGameAsync(Func<OnlineGame, Task> test) =>
            _ui.RunAsync(async () =>
            {
                await using OnlineGame game =
                    await OnlineGame.StartAsync(_server, _ui);

                await test(game);
            });

        // The position a player's board shows, as one string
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
                    "MoveApplied at both players");

                AppliedMove move = game.Black.Moves[0];

                Assert.Equal(1, move.GameNumber);
                Assert.Equal(1, move.Ply);
                Assert.Equal(E2, move.From);
                Assert.Equal(E4, move.To);
                Assert.Null(move.Result);

                // The clock came in the same message
                Assert.True(move.Clock.IsRunning);
                Assert.Equal(PieceColor.Black, move.Clock.ActivePlayer);
                Assert.InRange(move.Clock.WhiteMilliseconds, 170_000, 180_000);
                Assert.InRange(move.Clock.BlackMilliseconds, 179_000, 180_000);

                // Both players received the same message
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
                    "three moves on both boards");

                Assert.Equal([1, 2, 3], game.Black.Moves.Select(m => m.Ply));

                Assert.Equal(Picture(game.White), Picture(game.Black));
                Assert.Equal(PieceType.Knight, game.Black.PieceAt(F3)?.Type);
                Assert.Equal(PieceColor.Black, game.White.PieceAt(E5)?.Color);
            });

        [Fact]
        public Task Board_ThatMissedMove_CatchesUpFromServerSnapshot() =>
            WithGameAsync(async game =>
            {
                // Move 1 "did not reach" Black's board
                game.Black.LoseIncomingMoves = true;

                Assert.True(await game.White.Connection.SendMoveAsync(game.RoomId, E2, E4));

                await _ui.WaitUntilAsync(
                    () => game.Black.Moves.Count == 1 && game.White.ShownMoveCount == 1,
                    "move 1 broadcast");

                Assert.Equal(0, game.Black.ShownMoveCount);

                // Move 2 arrives with Ply = 2, but Black's board has no moves:
                // the board must notice the gap and take the position from the server.
                game.Black.LoseIncomingMoves = false;

                Assert.True(await game.Black.Connection.SendMoveAsync(game.RoomId, E7, E5));

                await _ui.WaitUntilAsync(
                    () => game.Black.ShownMoveCount == 2,
                    "Black's board caught up with the server through a snapshot");

                Assert.Null(game.Black.PieceAt(E2));
                Assert.Equal(PieceColor.White, game.Black.PieceAt(E4)?.Color);
                Assert.Null(game.Black.PieceAt(E7));
                Assert.Equal(PieceColor.Black, game.Black.PieceAt(E5)?.Color);

                await _ui.WaitUntilAsync(
                    () => game.White.ShownMoveCount == 2,
                    "move 2 on White's board");

                Assert.Equal(Picture(game.White), Picture(game.Black));

                // After the recovery the game goes on as usual
                Assert.True(await game.White.Connection.SendMoveAsync(game.RoomId, D2, D4));

                await _ui.WaitUntilAsync(
                    () => game.White.ShownMoveCount == 3 && game.Black.ShownMoveCount == 3,
                    "move 3 on both boards");

                Assert.Equal(Picture(game.White), Picture(game.Black));
            });

        // Recovery from a snapshot must restore the clocks too,
        // not only the position.
        [Fact]      
        public Task Board_AfterResync_ShowsServerClock() =>
            WithGameAsync(async game =>
            {
                game.Black.LoseIncomingMoves = true;

                Assert.True(await game.White.Connection.SendMoveAsync(game.RoomId, E2, E4));
                Assert.True(await game.Black.Connection.SendMoveAsync(game.RoomId, E7, E5));

                await _ui.WaitUntilAsync(
                    () => game.Black.Moves.Count == 2,
                    "moves 1 and 2 broadcast");

                game.Black.LoseIncomingMoves = false;

                // White made half-move 3: now Black's clock must run
                Assert.True(await game.White.Connection.SendMoveAsync(game.RoomId, G1, F3));

                await _ui.WaitUntilAsync(
                    () => game.Black.ShownMoveCount == 3,
                    "Black's board caught up with the server through a snapshot");

                await _ui.SettleAsync();

                ChessClock? clock = game.Black.Board.HistoryPanel.Clock;
                Assert.NotNull(clock);

                TimeSpan whiteBefore = clock.WhiteTime;
                TimeSpan blackBefore = clock.BlackTime;

                await _ui.WaitUntilAsync(
                    () => clock.WhiteTime != whiteBefore || clock.BlackTime != blackBefore,
                    "the clock on Black's board is running");

                Assert.True(
                    clock.WhiteTime == whiteBefore,
                    "After a snapshot recovery the board keeps running White's clock, " +
                    "although it is Black's move on the server: the position was restored, the clocks were not.");

                Assert.True(clock.BlackTime < blackBefore);
            });

        [Fact]
        public Task AllServerMessages_AreRaisedInThreadThatCreatedService() =>
            WithGameAsync(async game =>
            {
                TestClient white = game.White;
                TestClient black = game.Black;
                string roomId = game.RoomId;

                // Go through every message the server can send now
                Assert.True(await white.Connection.SendMoveAsync(roomId, E2, E4));
                await _ui.WaitUntilAsync(() => white.Moves.Count == 1, "MoveApplied");

                Assert.True(await black.Connection.TryDrawAsync(roomId));
                await _ui.WaitUntilAsync(() => white.DrawOffers == 1, "DrawOffered at the opponent");
                Assert.True(await white.Connection.TryDeclineDrawOnline(roomId));

                Assert.True(await black.Connection.TryResignAsync(roomId));
                await _ui.WaitUntilAsync(() => white.Results.Count == 1, "GameFinished");

                Assert.True(await black.Connection.TryOfferRematchAsync(roomId));
                await _ui.WaitUntilAsync(() => white.RematchOffers == 1, "RematchOffered at the opponent");

                Assert.True(await white.Connection.TryAcceptRematchAsync(roomId));
                await _ui.WaitUntilAsync(() => white.Starts.Count == 2, "rematch GameStarted");

                // Every message reached its subscriber: the name in _connection.On(...)
                // matched the IChessClient method name on the server.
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

                // The service itself moves events to the UI thread.
                // The subscriber needs neither a Dispatcher nor an Application.
                Assert.All(white.EventLog, e =>
                    Assert.True(
                        e.ThreadId == _ui.ThreadId,
                        $"Event {e.Event} was not raised on the UI thread"));
            });

        [Fact]
        public Task GameFinished_ReachesBothClients_WithWinnerAndReason() =>
            WithGameAsync(async game =>
            {
                Assert.True(await game.Black.Connection.TryResignAsync(game.RoomId));

                await _ui.WaitUntilAsync(
                    () => game.White.Results.Count == 1 && game.Black.Results.Count == 1,
                    "GameFinished at both players");

                var expected = new GameResult(PieceColor.White, GameEndReason.Resignation);

                Assert.Equal(expected, game.White.Results[0]);
                Assert.Equal(expected, game.Black.Results[0]);
            });

        [Fact]
        public Task Rematch_StartsGameTwoOnBothBoards_AndPlyRestarts() =>
            WithGameAsync(async game =>
            {
                string roomId = game.RoomId;

                // Game 1: 1. e4, Black resigns
                Assert.True(await game.White.Connection.SendMoveAsync(roomId, E2, E4));
                Assert.True(await game.Black.Connection.TryResignAsync(roomId));

                await _ui.WaitUntilAsync(
                    () => game.White.Results.Count == 1 && game.Black.Results.Count == 1,
                    "game 1 over for both");

                // Black offers a rematch, White accepts
                Assert.True(await game.Black.Connection.TryOfferRematchAsync(roomId));
                Assert.True(await game.White.Connection.TryAcceptRematchAsync(roomId));

                await _ui.WaitUntilAsync(
                    () => game.White.Starts.Count == 2 && game.Black.Starts.Count == 2,
                    "rematch GameStarted at both players");

                Assert.Equal(2, game.White.Starts[1].GameNumber);
                Assert.Equal(2, game.Black.Starts[1].GameNumber);

                // Both boards started from a clean position, the host's and the guest's
                foreach (TestClient client in new[] { game.White, game.Black })
                {
                    Assert.Equal(0, client.ShownMoveCount);
                    Assert.NotNull(client.PieceAt(E2));
                    Assert.Null(client.PieceAt(E4));
                }

                // Game 2: 1. d4 d5 is applied on both boards
                Assert.True(await game.White.Connection.SendMoveAsync(roomId, D2, D4));
                Assert.True(await game.Black.Connection.SendMoveAsync(
                    roomId, new Position(1, 3), new Position(3, 3)));

                await _ui.WaitUntilAsync(
                    () => game.White.ShownMoveCount == 2 && game.Black.ShownMoveCount == 2,
                    "rematch moves on both boards");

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

        #region Declines reach the offerer

        [Fact]
        public Task DrawDeclined_ReachesOfferer_AndShowsStatus() =>
            WithGameAsync(async game =>
            {
                // The same instance that lives in MainWindowViewModel.Setup
                var blackSetup = new Chess.Wpf.ViewModels.GameSetupViewModel(game.Black.Connection);

                Assert.True(await game.Black.Connection.TryDrawAsync(game.RoomId));
                await _ui.WaitUntilAsync(() => game.White.DrawOffers == 1, "DrawOffered at White");

                Assert.True(await game.White.Connection.TryDeclineDrawOnline(game.RoomId));
                await _ui.WaitUntilAsync(() => game.Black.DrawDeclines == 1, "DrawDeclined at Black");

                Assert.Equal(0, game.White.DrawDeclines);
                Assert.Contains("Declined a Draw", blackSetup.StatusText);
            });

        [Fact]
        public Task RematchDeclined_ReachesOfferer_AndShowsStatus() =>
            WithGameAsync(async game =>
            {
                var blackSetup = new Chess.Wpf.ViewModels.GameSetupViewModel(game.Black.Connection);

                Assert.True(await game.Black.Connection.TryResignAsync(game.RoomId));
                await _ui.WaitUntilAsync(() => game.White.Results.Count == 1, "GameFinished");

                Assert.True(await game.Black.Connection.TryOfferRematchAsync(game.RoomId));
                await _ui.WaitUntilAsync(() => game.White.RematchOffers == 1, "RematchOffered at White");

                Assert.True(await game.White.Connection.TryDeclineRematchAsync(game.RoomId));
                await _ui.WaitUntilAsync(() => game.Black.RematchDeclines == 1, "RematchDeclined at Black");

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
                    "GameFinished at both");

                Assert.True(await game.Black.Connection.TryOfferRematchAsync(game.RoomId));
                Assert.True(await game.White.Connection.TryOfferRematchAsync(game.RoomId));

                await _ui.WaitUntilAsync(
                    () => game.White.Starts.Count == 2 && game.Black.Starts.Count == 2,
                    "rematch GameStarted at both");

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
                    "GameFinished at both");

                // The decline reaches the offerer
                Assert.True(await game.Black.Connection.TryOfferNewGameAsync(game.RoomId));
                await _ui.WaitUntilAsync(() => game.White.NewGameOffers == 1, "NewGameOffered at White");
                Assert.True(await game.White.Connection.TryDeclineNewGameAsync(game.RoomId));
                await _ui.WaitUntilAsync(() => game.Black.NewGameDeclines == 1, "NewGameDeclined at Black");

                // The second offer is accepted: both in the lobby, time reset
                Assert.True(await game.Black.Connection.TryOfferNewGameAsync(game.RoomId));
                await _ui.WaitUntilAsync(() => game.White.NewGameOffers == 2, "second NewGameOffered");
                Assert.True(await game.White.Connection.TryAcceptNewGameAsync(game.RoomId));
                await _ui.WaitUntilAsync(
                    () => game.White.NewGameAccepts == 1 && game.Black.NewGameAccepts == 1,
                    "NewGameAccepted at both");

                Assert.Null(game.White.RoomUpdates[^1].TimeControl);
                Assert.Null(game.Black.RoomUpdates[^1].TimeControl);

                Assert.True(await game.White.Connection.ConfigureTimeAsync(
                    game.RoomId, GameMode.Rapid, 10, 5));
                Assert.True(await game.White.Connection.StartGameAsync(game.RoomId));
                await _ui.WaitUntilAsync(
                    () => game.White.Starts.Count == 2 && game.Black.Starts.Count == 2,
                    "new game GameStarted at both");

                Assert.Equal(2, game.Black.Starts[1].GameNumber);
                Assert.Equal(10, game.Black.Starts[1].Room.TimeControl!.Minutes);
            });

        #endregion
    }
}
