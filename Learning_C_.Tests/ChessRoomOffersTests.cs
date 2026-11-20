using Chess.Core.AppConstants;
using Chess.Core.Models;
using Chess.Server;

namespace Learning_C_.Tests
{
    // A3 из remain_to_do: предложения ничьей и реванша (кто получает
    // отказ, встречный реванш, когда предложение снимается).
    public class ChessRoomOffersTests
    {
        private const string White = "client-white";
        private const string Black = "client-black";
        private const string Third = "client-third";
        private const string RoomId = "TESTROOM";

        private static readonly Position E2 = new(6, 4);
        private static readonly Position E4 = new(4, 4);
        private static readonly Position E7 = new(1, 4);
        private static readonly Position E5 = new(3, 4);
        private static readonly Position D2 = new(6, 3);
        private static readonly Position D4 = new(4, 3);

        private static ChessRoom CreateLobby(bool configureTime = true)
        {
            var room = new ChessRoom();

            Assert.NotNull(room.TryJoin(White, null, out _));
            Assert.NotNull(room.TryJoin(Black, null, out _));

            if (configureTime)
                Assert.True(room.TryConfigureTime(White, GameMode.Blitz, 3, 0));

            return room;
        }

        private static ChessRoom CreatePlayingRoom()
        {
            var room = CreateLobby();
            Assert.NotNull(room.TryStartGame(White, RoomId));
            return room;
        }

        private static ChessRoom CreateFinishedRoom()
        {
            var room = CreatePlayingRoom();
            Assert.NotNull(room.TryMakeMove(White, E2, E4));
            Assert.NotNull(room.TryResign(Black));
            return room;
        }

        private static GameSnapshot Snapshot(ChessRoom room) =>
            Assert.IsType<GameSnapshot>(room.TryGetSnapshot(White, RoomId));

        // ---------- реванш ----------

        [Fact]
        public void TryOfferRematch_DuringGame_IsRejected_AndGameContinues()
        {
            var room = CreatePlayingRoom();
            Assert.NotNull(room.TryMakeMove(White, E2, E4));

            Assert.Null(room.TryOfferRematch(Black, RoomId, out GameStartInfo? start));
            Assert.Null(start);

            // Партия не перезапустилась: та же партия, тот же ход на доске,
            // и чёрные продолжают с второго полухода.
            GameSnapshot snapshot = Snapshot(room);
            Assert.Equal(GamePhase.Playing, snapshot.Phase);
            Assert.Equal(1, snapshot.GameNumber);
            Assert.Single(snapshot.Moves);

            AppliedMove? reply = room.TryMakeMove(Black, E7, E5);
            Assert.NotNull(reply);
            Assert.Equal(2, reply.Ply);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]   // время не настроено: раньше здесь падал StartLocked
        public void TryOfferRematch_InLobby_IsRejected_AndDoesNotStartGame(bool configureTime)
        {
            var room = CreateLobby(configureTime);

            Assert.Null(room.TryOfferRematch(Black, RoomId, out GameStartInfo? start));
            Assert.Null(start);

            Assert.Equal(GamePhase.Lobby, Snapshot(room).Phase);
        }

        [Fact]
        public void TryOfferRematch_ByGuestInLobby_DoesNotBypassHostStart()
        {
            var room = CreateLobby();

            room.TryOfferRematch(Black, RoomId, out _);
            room.TryOfferRematch(White, RoomId, out _);

            // Запустить первую партию может только хост через StartGame
            Assert.Equal(GamePhase.Lobby, Snapshot(room).Phase);
            GameStartInfo? first = room.TryStartGame(White, RoomId);
            Assert.NotNull(first);
            Assert.Equal(1, first.GameNumber);
        }

        [Fact]
        public void TryOfferRematch_SamePlayerTwice_SecondIsRejected_AndNothingStarts()
        {
            var room = CreateFinishedRoom();

            Assert.Equal(White, room.TryOfferRematch(Black, RoomId, out _));
            Assert.Null(room.TryOfferRematch(Black, RoomId, out GameStartInfo? start));
            Assert.Null(start);

            Assert.Equal(GamePhase.Finished, Snapshot(room).Phase);
        }

        [Fact]
        public void TryOfferRematch_ByOutsider_IsRejected()
        {
            var room = CreateFinishedRoom();

            Assert.Null(room.TryOfferRematch(Third, RoomId, out GameStartInfo? start));
            Assert.Null(start);
        }

        [Fact]
        public void TryOfferRematch_CounterOffer_StartsGameTwo()
        {
            var room = CreateFinishedRoom();

            Assert.Equal(White, room.TryOfferRematch(Black, RoomId, out GameStartInfo? first));
            Assert.Null(first);

            // Белые тоже нажали «Реванш» — это согласие, а не второе предложение
            Assert.Null(room.TryOfferRematch(White, RoomId, out GameStartInfo? start));

            Assert.NotNull(start);
            Assert.Equal(2, start.GameNumber);
            Assert.True(start.Room.IsStarted);
            Assert.True(start.Clock.IsRunning);
            Assert.Empty(room.Game.Board.MoveHistory);

            // После старта предложение не висит: принять его ещё раз нельзя
            Assert.Null(room.TryAcceptRematch(White, RoomId));
        }

        [Fact]
        public void TryDeclineRematch_ReturnsOfferer_AndAllowsNewOffer()
        {
            var room = CreateFinishedRoom();
            Assert.Equal(White, room.TryOfferRematch(Black, RoomId, out _));

            // Отказ уходит тому, кто предлагал
            Assert.Equal(Black, room.TryDeclineRematch(White));

            // Предложение снято: принять нечего, предложить можно снова
            Assert.Null(room.TryAcceptRematch(White, RoomId));
            Assert.Equal(White, room.TryOfferRematch(Black, RoomId, out _));
        }

        [Fact]
        public void TryDeclineRematch_ByOffererOrWithoutOffer_IsRejected()
        {
            var room = CreateFinishedRoom();

            Assert.Null(room.TryDeclineRematch(White));

            Assert.Equal(White, room.TryOfferRematch(Black, RoomId, out _));
            Assert.Null(room.TryDeclineRematch(Black));
            Assert.Null(room.TryDeclineRematch(Third));

            // Предложение осталось в силе
            Assert.NotNull(room.TryAcceptRematch(White, RoomId));
        }

        // ---------- ничья ----------

        [Fact]
        public void TryDeclineDraw_ReturnsOfferer_AndAllowsNewOffer()
        {
            var room = CreatePlayingRoom();
            Assert.Equal(White, room.TryOfferDraw(Black));

            Assert.Equal(Black, room.TryDeclineDraw(White));

            Assert.Null(room.TryAcceptDraw(White));
            Assert.Equal(White, room.TryOfferDraw(Black));
        }

        [Fact]
        public void TryDeclineDraw_ByOffererOrOutsiderOrWithoutOffer_IsRejected()
        {
            var room = CreatePlayingRoom();

            Assert.Null(room.TryDeclineDraw(White));

            Assert.Equal(White, room.TryOfferDraw(Black));
            Assert.Null(room.TryDeclineDraw(Black));
            Assert.Null(room.TryDeclineDraw(Third));

            Assert.NotNull(room.TryAcceptDraw(White));
        }

        [Fact]
        public void OpponentMove_ClearsDrawOffer_AndNewOfferIsAllowed()
        {
            var room = CreatePlayingRoom();
            Assert.NotNull(room.TryMakeMove(White, E2, E4));
            Assert.Equal(Black, room.TryOfferDraw(White));

            // Чёрные ответили ходом — это отказ
            Assert.NotNull(room.TryMakeMove(Black, E7, E5));

            Assert.Null(room.TryAcceptDraw(Black));
            Assert.Equal(Black, room.TryOfferDraw(White));
        }

        [Fact]
        public void OfferersOwnMove_KeepsDrawOffer()
        {
            var room = CreatePlayingRoom();

            // Белые предлагают ничью и делают свой ход
            Assert.Equal(Black, room.TryOfferDraw(White));
            Assert.NotNull(room.TryMakeMove(White, E2, E4));

            GameResult? result = room.TryAcceptDraw(Black);
            Assert.Equal(new GameResult(null, GameEndReason.DrawAgreement), result);
        }

        [Fact]
        public void RejectedMoves_KeepDrawOffer()
        {
            var room = CreatePlayingRoom();
            Assert.Equal(Black, room.TryOfferDraw(White));

            // Не очередь чёрных, чужая фигура, посторонний, пустая клетка
            Assert.Null(room.TryMakeMove(Black, E7, E5));
            Assert.Null(room.TryMakeMove(Black, D2, D4));
            Assert.Null(room.TryMakeMove(Third, E2, E4));
            Assert.Null(room.TryMakeMove(White, E4, E5));

            Assert.NotNull(room.TryAcceptDraw(Black));
        }
    }
}
