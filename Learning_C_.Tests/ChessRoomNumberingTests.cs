using Chess.Core.AppConstants;
using Chess.Core.Models;
using Chess.Server;

namespace Learning_C_.Tests
{
    // Шаг 3: номера в сообщениях. Клиент находит пропуск по правилу
    // «номер полухода = число ходов на моей доске + 1» и при расхождении
    // берёт снимок. Эти тесты проверяют, что комната выдаёт номера,
    // на которые такое правило может опираться.
    public class ChessRoomNumberingTests
    {
        private const string White = "client-white";
        private const string Black = "client-black";
        private const string RoomId = "TESTROOM";

        private static readonly Position E2 = new(6, 4);
        private static readonly Position E4 = new(4, 4);
        private static readonly Position E7 = new(1, 4);
        private static readonly Position E5 = new(3, 4);
        private static readonly Position D2 = new(6, 3);
        private static readonly Position D4 = new(4, 3);

        private static ChessRoom CreateStartedRoom()
        {
            var room = new ChessRoom();

            Assert.NotNull(room.TryJoin(White, null, out _));
            Assert.NotNull(room.TryJoin(Black, null, out _));
            Assert.True(room.TryConfigureTime(White, GameMode.Blitz, 3, 0));
            Assert.NotNull(room.TryStartGame(White, RoomId));

            return room;
        }

        [Fact]
        public void TryMakeMove_RejectedMove_DoesNotConsumePly()
        {
            var room = CreateStartedRoom();

            Assert.Equal(1, room.TryMakeMove(White, E2, E4)?.Ply);

            // Отклонённые ходы: не по правилам и не в свою очередь
            Assert.Null(room.TryMakeMove(Black, E7, new Position(4, 4)));
            Assert.Null(room.TryMakeMove(White, D2, D4));

            // Следующий принятый ход получает следующий номер без пропусков
            Assert.Equal(2, room.TryMakeMove(Black, E7, E5)?.Ply);
        }

        [Fact]
        public void TryMakeMove_PlyAlwaysEqualsSnapshotMoveCount()
        {
            var room = CreateStartedRoom();

            (string Player, Position From, Position To)[] moves =
            [
                (White, E2, E4),
                (Black, E7, E5),
                (White, D2, D4)
            ];

            foreach (var (player, from, to) in moves)
            {
                AppliedMove? applied = room.TryMakeMove(player, from, to);
                GameSnapshot? snapshot = room.TryGetSnapshot(player, RoomId);

                Assert.NotNull(applied);
                Assert.NotNull(snapshot);

                // На этом равенстве держится восстановление клиента:
                // после RestoreSnapshot его счётчик ходов совпадает с Ply сервера.
                Assert.Equal(snapshot.Moves.Length, applied.Ply);
                Assert.Equal(snapshot.GameNumber, applied.GameNumber);
            }
        }

        [Fact]
        public void TryGetSnapshot_CarriesGameNumberAndMoves()
        {
            var room = CreateStartedRoom();
            Assert.NotNull(room.TryMakeMove(White, E2, E4));
            Assert.NotNull(room.TryMakeMove(Black, E7, E5));

            GameSnapshot? snapshot = room.TryGetSnapshot(Black, RoomId);

            Assert.NotNull(snapshot);
            Assert.Equal(RoomId, snapshot.RoomId);
            Assert.Equal(1, snapshot.GameNumber);
            Assert.True(snapshot.IsStarted);
            Assert.NotNull(snapshot.TimeControl);
            Assert.Equal(3, snapshot.TimeControl.Minutes);

            Assert.Equal(2, snapshot.Moves.Length);
            Assert.Equal((E2, E4, PieceColor.White),
                (snapshot.Moves[0].From, snapshot.Moves[0].To, snapshot.Moves[0].Color));
            Assert.Equal((E7, E5, PieceColor.Black),
                (snapshot.Moves[1].From, snapshot.Moves[1].To, snapshot.Moves[1].Color));
        }

        [Fact]
        public void TryGetSnapshot_AfterRematch_HasNextGameNumberAndNoMoves()
        {
            var room = CreateStartedRoom();
            Assert.NotNull(room.TryMakeMove(White, E2, E4));
            Assert.NotNull(room.TryResign(Black));

            // Между партиями снимок относится к оконченной партии
            GameSnapshot? finished = room.TryGetSnapshot(White, RoomId);
            Assert.NotNull(finished);
            Assert.Equal(1, finished.GameNumber);
            Assert.False(finished.IsStarted);
            Assert.Single(finished.Moves);

            Assert.Equal(White, room.TryOfferRematch(Black, RoomId, out _));
            Assert.NotNull(room.TryAcceptRematch(White, RoomId));

            GameSnapshot? rematch = room.TryGetSnapshot(White, RoomId);
            Assert.NotNull(rematch);
            Assert.Equal(2, rematch.GameNumber);
            Assert.True(rematch.IsStarted);
            Assert.Empty(rematch.Moves);
        }

        [Fact]
        public void TryGetSnapshot_RejectsOutsider()
        {
            var room = CreateStartedRoom();

            Assert.Null(room.TryGetSnapshot("client-unknown", RoomId));
        }
    }
}
