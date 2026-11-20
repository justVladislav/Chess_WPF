using Chess.Core.AppConstants;
using Chess.Core.Models;
using Chess.Server;
using Learning_C_.Tests.Support;

namespace Learning_C_.Tests
{
    // A2 из remain_to_do: место гостя держится по токену. Если гость ушёл
    // из лобби и не вернулся за grace, место освобождается — один раз,
    // и только в лобби. Время идёт по ManualTimeProvider, ждать не нужно.
    public class ChessRoomGuestSeatTests
    {
        private const string White = "client-white";
        private const string Black = "client-black";
        private const string BlackAgain = "client-black-2";
        private const string Third = "client-third";
        private const string RoomId = "TESTROOM";

        private static readonly TimeSpan Grace = ChessRoom.GuestSeatGrace;
        private static readonly TimeSpan JustBefore = Grace - TimeSpan.FromSeconds(1);

        private readonly ManualTimeProvider _time = new();
        private readonly ChessRoom _room;
        private readonly string _blackToken;

        public ChessRoomGuestSeatTests()
        {
            _room = new ChessRoom(_time);

            Assert.NotNull(_room.TryJoin(White, null, out _));
            _blackToken = _room.TryJoin(Black, null, out _)!.RejoinToken;
            Assert.True(_room.TryConfigureTime(White, GameMode.Blitz, 3, 0));
        }

        [Fact]
        public void GuestLeftLobby_SeatIsHeldDuringGrace()
        {
            _room.MarkDisconnected(Black);
            _time.Advance(JustBefore);

            Assert.False(_room.TryReleaseAbandonedGuest());

            ChessRoomInfo info = _room.GetInfo(RoomId);
            Assert.True(info.HasBlack);
            Assert.False(info.BlackOnline);
            Assert.Null(_room.TryJoin(Third, null, out _));
        }

        [Fact]
        public void GuestLeftLobby_AfterGrace_SeatIsReleasedForThirdPlayer()
        {
            _room.MarkDisconnected(Black);
            _time.Advance(Grace);

            Assert.True(_room.TryReleaseAbandonedGuest());

            ChessRoomInfo info = _room.GetInfo(RoomId);
            Assert.False(info.HasBlack);
            Assert.False(info.BlackOnline);

            RoomJoinResult? third = _room.TryJoin(Third, null, out _);
            Assert.NotNull(third);
            Assert.Equal(PieceColor.Black, third.Color);
            Assert.False(third.Resumed);

            // Новый гость — полноценный участник
            Assert.NotNull(_room.TryStartGame(White, RoomId));
        }

        [Fact]
        public void ReleasedSeat_IsReportedOnlyOnce()
        {
            _room.MarkDisconnected(Black);
            _time.Advance(Grace);

            Assert.True(_room.TryReleaseAbandonedGuest());

            // ClockWatcher вызывает метод каждые 250 мс: повторной рассылки быть не должно
            _time.Advance(TimeSpan.FromMinutes(5));
            Assert.False(_room.TryReleaseAbandonedGuest());
        }

        [Fact]
        public void OldToken_IsRejectedAfterRelease()
        {
            _room.MarkDisconnected(Black);
            _time.Advance(Grace);
            Assert.True(_room.TryReleaseAbandonedGuest());

            Assert.Null(_room.TryJoin(BlackAgain, _blackToken, out _));
        }

        [Fact]
        public void GuestReturnedByToken_SeatIsNotReleased()
        {
            _room.MarkDisconnected(Black);
            _time.Advance(JustBefore);

            RoomJoinResult? back = _room.TryJoin(BlackAgain, _blackToken, out _);
            Assert.NotNull(back);
            Assert.True(back.Resumed);

            _time.Advance(TimeSpan.FromMinutes(5));
            Assert.False(_room.TryReleaseAbandonedGuest());
            Assert.True(_room.GetInfo(RoomId).HasBlack);
        }

        [Fact]
        public void GuestLeftAgain_GraceCountsFromLastDisconnect()
        {
            _room.MarkDisconnected(Black);
            _time.Advance(JustBefore);
            Assert.NotNull(_room.TryJoin(BlackAgain, _blackToken, out _));

            _room.MarkDisconnected(BlackAgain);
            _time.Advance(TimeSpan.FromSeconds(10));

            // С первого ухода прошло больше grace, со второго — нет
            Assert.False(_room.TryReleaseAbandonedGuest());

            _time.Advance(Grace);
            Assert.True(_room.TryReleaseAbandonedGuest());
        }

        [Fact]
        public void GuestOnline_SeatIsNotReleased()
        {
            _time.Advance(TimeSpan.FromMinutes(5));

            Assert.False(_room.TryReleaseAbandonedGuest());
            Assert.True(_room.GetInfo(RoomId).HasBlack);
        }

        [Fact]
        public void LobbyWithoutGuest_ReleaseReportsNothing()
        {
            var room = new ChessRoom(_time);
            Assert.NotNull(room.TryJoin(White, null, out _));
            _time.Advance(TimeSpan.FromMinutes(5));

            Assert.False(room.TryReleaseAbandonedGuest());
        }

        [Fact]
        public void HostLeftLobby_SeatsStayTaken()
        {
            _room.MarkDisconnected(White);
            _time.Advance(TimeSpan.FromMinutes(5));

            Assert.False(_room.TryReleaseAbandonedGuest());

            ChessRoomInfo info = _room.GetInfo(RoomId);
            Assert.True(info.HasWhite);
            Assert.False(info.WhiteOnline);
            Assert.True(info.HasBlack);
            Assert.Null(_room.TryJoin(Third, null, out _));
        }

        [Theory]
        [InlineData(GamePhase.Playing)]
        [InlineData(GamePhase.Finished)]
        public void GuestLeftAfterStart_KeepsSeatForever_AndCanRejoin(GamePhase phase)
        {
            Assert.NotNull(_room.TryStartGame(White, RoomId));

            if (phase == GamePhase.Finished)
                Assert.NotNull(_room.TryResign(White));

            _room.MarkDisconnected(Black);
            _time.Advance(TimeSpan.FromMinutes(30));

            Assert.False(_room.TryReleaseAbandonedGuest());
            Assert.True(_room.GetInfo(RoomId).HasBlack);

            // Посторонний с кодом комнаты не займёт место чёрных
            Assert.Null(_room.TryJoin(Third, null, out _));

            RoomJoinResult? back = _room.TryJoin(BlackAgain, _blackToken, out _);
            Assert.NotNull(back);
            Assert.Equal(PieceColor.Black, back.Color);
            Assert.True(back.Resumed);
        }
    }
}
