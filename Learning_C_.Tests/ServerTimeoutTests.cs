using Chess.Core.AppConstants;
using Chess.Core.Models;
using Chess.Server;
using Learning_C_.Tests.Support;
using Microsoft.Extensions.Logging.Abstractions;

namespace Learning_C_.Tests
{
    // B1: окончание партии по времени на сервере.
    // Часы комнаты идут по ManualTimeProvider — минуту ждать не нужно.
    public class ServerTimeoutTests
    {
        private const string White = "client-white";
        private const string Black = "client-black";
        private const string RoomId = "TESTROOM";

        private static readonly Position E2 = new(6, 4);
        private static readonly Position E4 = new(4, 4);
        private static readonly Position E7 = new(1, 4);
        private static readonly Position E5 = new(3, 4);

        private static readonly TimeSpan OneMinute = TimeSpan.FromMinutes(1);
        private static readonly TimeSpan OneSecond = TimeSpan.FromSeconds(1);

        private readonly ManualTimeProvider _time = new();

        // Партия 1+0 началась, ходят белые
        private ChessRoom StartGame()
        {
            var room = new ChessRoom(_time);

            Assert.NotNull(room.TryJoin(White, null, out _));
            Assert.NotNull(room.TryJoin(Black, null, out _));
            Assert.True(room.TryConfigureTime(White, GameMode.Bullet, 1, 0));
            Assert.NotNull(room.TryStartGame(White, RoomId));

            return room;
        }

        [Fact]
        public void WhiteFlagFalls_BlackWinsOnTimeout()
        {
            ChessRoom room = StartGame();

            _time.Advance(OneMinute - OneSecond);
            Assert.Null(room.TryFinishOnTimeout());

            _time.Advance(OneSecond);
            GameResult? result = room.TryFinishOnTimeout();

            Assert.Equal(new GameResult(PieceColor.Black, GameEndReason.Timeout), result);
            Assert.Null(room.TryFinishOnTimeout());       // партия уже окончена
        }

        [Fact]
        public void BlackFlagFalls_WhiteWinsOnTimeout()
        {
            ChessRoom room = StartGame();

            _time.Advance(TimeSpan.FromSeconds(10));
            Assert.NotNull(room.TryMakeMove(White, E2, E4, null));

            // Часы белых стоят: у них ещё 50 с, падает флаг чёрных
            _time.Advance(OneMinute);

            Assert.Equal(
                new GameResult(PieceColor.White, GameEndReason.Timeout),
                room.TryFinishOnTimeout());
        }

        [Fact]
        public void MoveAfterFlagFell_IsRejected_EvenBeforeWatcherNoticed()
        {
            ChessRoom room = StartGame();
            Assert.NotNull(room.TryMakeMove(White, E2, E4, null));

            _time.Advance(OneMinute);

            // ClockWatcher ещё не прошёл по комнате, но ход уже не принимается
            Assert.Null(room.TryMakeMove(Black, E7, E5, null));
            Assert.Equal(
                new GameResult(PieceColor.White, GameEndReason.Timeout),
                room.TryFinishOnTimeout());
        }

        [Fact]
        public async Task ClockWatcher_SendsGameFinishedOnce_ToBothPlayers()
        {
            var env = new FakeHubEnvironment(_time);
            var watcher = new ClockWatcher(env.Rooms, env.HubContext, NullLogger<ClockWatcher>.Instance);
            await StartGameViaHubAsync(env);

            _time.Advance(OneMinute);
            await watcher.SweepAsync();
            await watcher.SweepAsync();                  // следующий тик ничего не шлёт

            AssertGameFinishedOnce(env);
        }

        // B3: ход пришёл после падения флага, но раньше тика ClockWatcher
        [Fact]
        public async Task MoveAfterFlag_HubSendsGameFinishedAtOnce()
        {
            var env = new FakeHubEnvironment(_time);
            var watcher = new ClockWatcher(env.Rooms, env.HubContext, NullLogger<ClockWatcher>.Instance);
            string roomId = await StartGameViaHubAsync(env);

            _time.Advance(OneMinute);

            Assert.False(await env.HubFor(White).MakeMove(roomId, E2, E4));
            AssertGameFinishedOnce(env);                 // не дожидаясь ClockWatcher

            await watcher.SweepAsync();
            AssertGameFinishedOnce(env);                 // и тик его не повторяет
        }

        private static async Task<string> StartGameViaHubAsync(FakeHubEnvironment env)
        {
            string roomId = env.HubFor(White).CreateRoom();
            Assert.NotNull(await env.HubFor(White).JoinRoom(roomId));
            Assert.NotNull(await env.HubFor(Black).JoinRoom(roomId));
            Assert.True(await env.HubFor(White).ConfigureTime(roomId, GameMode.Bullet, 1, 0));
            Assert.True(await env.HubFor(White).StartGame(roomId));
            env.ForgetDeliveries();
            return roomId;
        }

        // Каждый игрок получил GameFinished ровно один раз: белые просрочили
        private static void AssertGameFinishedOnce(FakeHubEnvironment env)
        {
            var expected = new GameResult(PieceColor.Black, GameEndReason.Timeout);

            foreach (string player in new[] { White, Black })
            {
                Delivery finished = Assert.Single(
                    env.ReceivedBy(player),
                    d => d.Message == nameof(IChessClient.GameFinished));

                Assert.Equal(expected, finished.Payload);
            }
        }
    }
}
