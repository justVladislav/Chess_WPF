using Chess.Core.AppConstants;
using Chess.Core.Models;
using Chess.Server;
using Learning_C_.Services;
using Learning_C_.ViewModels;

namespace Learning_C_.Tests.Support
{
    // Один игрок в сквозном тесте: настоящий сервис соединения и настоящая
    // ViewModel доски. Связки между ними повторяют MainWindow.xaml.cs:
    // GameStarted запускает доску, MoveApplied применяет ход сервера.
    // Создавать и использовать только в потоке UI (UiThread.RunAsync).
    public sealed class TestClient : IAsyncDisposable
    {
        public ChessConnectionService Connection { get; }
        public ChessBoardViewModel Board { get; }

        // Всё, что пришло от сервера, в порядке прихода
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

        // Имя события и поток, в котором сервис его поднял
        public List<(string Event, int ThreadId)> EventLog { get; } = new();

        // true — сообщения о ходах до доски не доходят («потерялись в сети»)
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

        // Число ходов, которое показывает панель истории
        public int ShownMoveCount =>
            Board.HistoryPanel.WhiteMoves.Count + Board.HistoryPanel.BlackMoves.Count;

        // Фигура на клетке доски — та, что нарисована в UI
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

    // JoinRoomAsync сохраняет сессию в %LOCALAPPDATA%\LearningChess\Sessions.
    // Тест убирает за собой файл своей комнаты, чтобы папка не росла.
    public static class SessionFiles
    {
        public static void DeleteFor(ChessConnectionService connection)
        {
            if (connection.CurrentRoomId is not string roomId ||
                connection.CurrentPlayerColor is not PieceColor color)
                return;

            string path = Path.Combine(
                Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData),
                "LearningChess",
                "Sessions",
                $"{roomId}_{color}.json");

            if (File.Exists(path))
                File.Delete(path);
        }
    }

    // Партия двух игроков на настоящем сервере, уже запущенная.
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

            // Ответ на вызов хаба и событие GameStarted приходят разными путями,
            // поэтому события нужно дождаться явно.
            await ui.WaitUntilAsync(
                () => white.Starts.Count == 1 && black.Starts.Count == 1,
                "GameStarted у обоих игроков");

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
