using Chess.Core.Models;
using Chess.Server;
using Chess.Wpf.Services;
using Chess.Wpf.ViewModels;

namespace Chess.Tests.Support
{
    // One player in an end-to-end test: a real connection service and a real
    // board ViewModel. The wiring between them mirrors MainWindow.xaml.cs:
    // GameStarted starts the board, MoveApplied applies the server move.
    // Create and use only on the UI thread (UiThread.RunAsync).
    public sealed class TestClient : IAsyncDisposable
    {
        public ChessConnectionService Connection { get; }
        public ChessBoardViewModel Board { get; }

        // Everything that came from the server, in arrival order
        public List<ChessRoomInfo> RoomUpdates { get; } = new();
        public List<GameStartInfo> Starts { get; } = new();
        public List<AppliedMove> Moves { get; } = new();
        public List<GameResult> Results { get; } = new();
        public int DrawOffers { get; private set; }
        public int RematchOffers { get; private set; }
        public int DrawDeclines { get; private set; }
        public int RematchDeclines { get; private set; }
        public int NewGameOffers { get; private set; }
        public int NewGameAccepts { get; private set; }
        public int NewGameDeclines { get; private set; }

        // Event name and the thread the service raised it on
        public List<(string Event, int ThreadId)> EventLog { get; } = new();

        // true: move messages do not reach the board ("lost in the network")
        public bool LoseIncomingMoves { get; set; }

        public TestClient(string hubUrl)
        {
            Connection = new ChessConnectionService(hubUrl);
            Board = new ChessBoardViewModel(Connection, new FakeDialogService());

            Connection.RoomUpdated += info =>
            {
                Log(nameof(IChessClient.RoomUpdated));
                RoomUpdates.Add(info);
            };

            Connection.GameStarted += start =>
            {
                Log(nameof(IChessClient.GameStarted));
                Starts.Add(start);

                TimeControl time = start.Room.TimeControl!;

                Board.Start(
                    time.Minutes,
                    time.IncrementSeconds,
                    start.GameNumber,
                    GameSessionMode.Online);

                Board.ApplyClockSnapshot(start.Clock);
            };

            Connection.MoveApplied += async move =>
            {
                Log(nameof(IChessClient.MoveApplied));
                Moves.Add(move);

                if (!LoseIncomingMoves)
                    await Board.ApplyServerMoveAsync(move);
            };

            Connection.GameFinished += result =>
            {
                Log(nameof(IChessClient.GameFinished));
                Results.Add(result);
            };

            Connection.DrawOffered += () =>
            {
                Log(nameof(IChessClient.DrawOffered));
                DrawOffers++;
            };

            Connection.RematchOffered += () =>
            {
                Log(nameof(IChessClient.RematchOffered));
                RematchOffers++;
            };

            Connection.DrawDeclined += () =>
            {
                Log(nameof(IChessClient.DrawDeclined));
                DrawDeclines++;
            };

            Connection.RematchDeclined += () =>
            {
                Log(nameof(IChessClient.RematchDeclined));
                RematchDeclines++;
            };

            Connection.NewGameOffered += () =>
            {
                Log(nameof(IChessClient.NewGameOffered));
                NewGameOffers++;
            };

            Connection.NewGameAccepted += () =>
            {
                Log(nameof(IChessClient.NewGameAccepted));
                NewGameAccepts++;
            };

            Connection.NewGameDeclined += () =>
            {
                Log(nameof(IChessClient.NewGameDeclined));
                NewGameDeclines++;
            };
        }

        // Number of moves the history panel shows
        public int ShownMoveCount =>
            Board.HistoryPanel.WhiteMoves.Count + Board.HistoryPanel.BlackMoves.Count;

        // The piece on a board square, as drawn in the UI
        public ChessPiece? PieceAt(Position position) =>
            Board.ChessBoardCells
                .Single(c => c.Row == position.Row && c.Column == position.Column)
                .Piece;

        private void Log(string eventName) =>
            EventLog.Add((eventName, Environment.CurrentManagedThreadId));

        public async ValueTask DisposeAsync()
        {
            SessionFiles.DeleteFor(Connection);
            await Connection.DisposeAsync();
        }
    }

    // JoinRoomAsync saves the session to %LOCALAPPDATA%\ChessWpf\Sessions.
    // The test removes its room's file so the folder does not grow.
    public static class SessionFiles
    {
        public static void DeleteFor(ChessConnectionService connection)
        {
            if (connection.CurrentRoomId is not string roomId ||
                connection.CurrentPlayerColor is not PieceColor color)
                return;

            RoomSessionStore.Delete(roomId, color);
        }
    }

    // A two-player game on a real server, already started.
    public sealed class OnlineGame : IAsyncDisposable
    {
        public required TestClient White { get; init; }
        public required TestClient Black { get; init; }
        public required string RoomId { get; init; }

        public static async Task<OnlineGame> StartAsync(
            ChessServerFixture server,
            UiThread ui)
        {
            var white = new TestClient(server.HubUrl);
            var black = new TestClient(server.HubUrl);

            await white.Connection.ConnectAsync();
            await black.Connection.ConnectAsync();

            string roomId = await white.Connection.CreateRoomAsync();

            Assert.Equal(PieceColor.White, await white.Connection.JoinRoomAsync(roomId));
            Assert.Equal(PieceColor.Black, await black.Connection.JoinRoomAsync(roomId));

            Assert.True(await white.Connection.ConfigureTimeAsync(
                roomId, GameMode.Blitz, 3, 0));

            Assert.True(await white.Connection.StartGameAsync(roomId));

            // The hub call result and the GameStarted event come by different paths,
            // so the event has to be awaited explicitly.
            await ui.WaitUntilAsync(
                () => white.Starts.Count == 1 && black.Starts.Count == 1,
                "GameStarted at both players");

            return new OnlineGame
            {
                White = white,
                Black = black,
                RoomId = roomId
            };
        }

        public async ValueTask DisposeAsync()
        {
            await White.DisposeAsync();
            await Black.DisposeAsync();
        }
    }
}
