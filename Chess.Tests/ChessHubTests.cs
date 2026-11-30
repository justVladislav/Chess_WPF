using Chess.Core.Models;
using Chess.Server;
using Chess.Tests.Support;

namespace Chess.Tests
{
    // The typed hub: which IChessClient messages each hub method sends
    // and to whom. No network: the hub is called directly
    // and FakeHubEnvironment records the deliveries.
    public class ChessHubTests
    {
        private const string White = "conn-white";
        private const string Black = "conn-black";
        private const string Outsider = "conn-outsider";

        private static readonly Position E2 = new(6, 4);
        private static readonly Position E4 = new(4, 4);
        private static readonly Position E7 = new(1, 4);
        private static readonly Position E5 = new(3, 4);
        private static readonly Position D2 = new(6, 3);
        private static readonly Position D4 = new(4, 3);

        // Room time moves only when the test says so (guest seats, room deletion)
        private readonly ManualTimeProvider _time = new();
        private readonly FakeHubEnvironment _env;

        public ChessHubTests()
        {
            _env = new FakeHubEnvironment(_time);
        }

        // A room with two players and a time control set, the game not started yet.
        private async Task<string> CreateReadyRoomAsync()
        {
            string roomId = _env.HubFor(White).CreateRoom();

            Assert.NotNull(await _env.HubFor(White).JoinRoom(roomId));
            Assert.NotNull(await _env.HubFor(Black).JoinRoom(roomId));
            Assert.True(await _env.HubFor(White).ConfigureTime(roomId, GameMode.Blitz, 3, 0));

            _env.ForgetDeliveries();
            return roomId;
        }

        private async Task<string> CreateStartedGameAsync()
        {
            string roomId = await CreateReadyRoomAsync();

            Assert.True(await _env.HubFor(White).StartGame(roomId));

            _env.ForgetDeliveries();
            return roomId;
        }

        // The connection received exactly one message, with this name and this payload type.
        private T OnlyMessage<T>(string connectionId, string message)
        {
            Delivery delivery = Assert.Single(_env.ReceivedBy(connectionId));

            Assert.Equal(message, delivery.Message);
            return Assert.IsType<T>(delivery.Payload);
        }

        private void AssertOnlyMessageWithoutPayload(string connectionId, string message)
        {
            Delivery delivery = Assert.Single(_env.ReceivedBy(connectionId));

            Assert.Equal(message, delivery.Message);
            Assert.Null(delivery.Payload);
        }

        #region Join, configure, start

        [Fact]
        public async Task JoinRoom_BroadcastsRoomUpdatedToEveryoneInRoom()
        {
            string roomId = _env.HubFor(White).CreateRoom();

            RoomJoinResult? white = await _env.HubFor(White).JoinRoom(roomId);
            Assert.Equal(PieceColor.White, white?.Color);
            _env.ForgetDeliveries();

            RoomJoinResult? black = await _env.HubFor(Black).JoinRoom(roomId);
            Assert.Equal(PieceColor.Black, black?.Color);

            // Both learn about the second player: the one who joined and the one already in the room
            foreach (string player in new[] { White, Black })
            {
                ChessRoomInfo info = OnlyMessage<ChessRoomInfo>(
                    player, nameof(IChessClient.RoomUpdated));

                Assert.Equal(roomId, info.RoomId);
                Assert.True(info.HasWhite);
                Assert.True(info.HasBlack);
                Assert.False(info.IsStarted);
            }
        }

        [Fact]
        public async Task JoinRoom_UnknownRoom_ReturnsNullAndSendsNothing()
        {
            Assert.Null(await _env.HubFor(White).JoinRoom("ZZZZZZZZ"));

            Assert.Empty(_env.AllDeliveries);
        }

        [Fact]
        public async Task ConfigureTime_BroadcastsSingleRoomUpdatedWithTimeControl()
        {
            string roomId = _env.HubFor(White).CreateRoom();
            await _env.HubFor(White).JoinRoom(roomId);
            await _env.HubFor(Black).JoinRoom(roomId);
            _env.ForgetDeliveries();

            Assert.True(await _env.HubFor(White).ConfigureTime(roomId, GameMode.Blitz, 3, 2));

            // No separate TimeConfigured any more: the time comes inside RoomUpdated
            foreach (string player in new[] { White, Black })
            {
                ChessRoomInfo info = OnlyMessage<ChessRoomInfo>(
                    player, nameof(IChessClient.RoomUpdated));

                Assert.NotNull(info.TimeControl);
                Assert.Equal(3, info.TimeControl.Minutes);
                Assert.Equal(2, info.TimeControl.IncrementSeconds);
                Assert.Equal(GameMode.Blitz, info.Mode);
            }
        }

        [Fact]
        public async Task ConfigureTime_ByGuest_IsRejectedAndSendsNothing()
        {
            string roomId = _env.HubFor(White).CreateRoom();
            await _env.HubFor(White).JoinRoom(roomId);
            await _env.HubFor(Black).JoinRoom(roomId);
            _env.ForgetDeliveries();

            Assert.False(await _env.HubFor(Black).ConfigureTime(roomId, GameMode.Blitz, 3, 0));

            Assert.Empty(_env.AllDeliveries);
        }

        [Fact]
        public async Task StartGame_BroadcastsGameStartedNumberOne()
        {
            string roomId = await CreateReadyRoomAsync();

            Assert.True(await _env.HubFor(White).StartGame(roomId));

            foreach (string player in new[] { White, Black })
            {
                GameStartInfo start = OnlyMessage<GameStartInfo>(
                    player, nameof(IChessClient.GameStarted));

                Assert.Equal(1, start.GameNumber);
                Assert.Equal(roomId, start.Room.RoomId);
                Assert.True(start.Room.IsStarted);
                Assert.True(start.Clock.IsRunning);
                Assert.Equal(PieceColor.White, start.Clock.ActivePlayer);
            }
        }

        [Fact]
        public async Task StartGame_ByGuest_IsRejectedAndSendsNothing()
        {
            string roomId = await CreateReadyRoomAsync();

            Assert.False(await _env.HubFor(Black).StartGame(roomId));

            Assert.Empty(_env.AllDeliveries);
        }

#endregion

        #region Moves

        [Fact]
        public async Task MakeMove_Accepted_BroadcastsExactlyOneMoveApplied()
        {
            string roomId = await CreateStartedGameAsync();
            _env.HubFor(Outsider);   // connected, but never joined the room

            Assert.True(await _env.HubFor(White).MakeMove(roomId, E2, E4));

            // One message per move: coordinates, numbers and clocks come together
            foreach (string player in new[] { White, Black })
            {
                AppliedMove move = OnlyMessage<AppliedMove>(
                    player, nameof(IChessClient.MoveApplied));

                Assert.Equal(1, move.GameNumber);
                Assert.Equal(1, move.Ply);
                Assert.Equal(E2, move.From);
                Assert.Equal(E4, move.To);
                Assert.True(move.Clock.IsRunning);
                Assert.Equal(PieceColor.Black, move.Clock.ActivePlayer);
                Assert.Null(move.Result);
            }

            Assert.Empty(_env.ReceivedBy(Outsider));
        }

        [Fact]
        public async Task MakeMove_Rejected_ReturnsFalseAndSendsNothing()
        {
            string roomId = await CreateStartedGameAsync();

            // Not their turn
            Assert.False(await _env.HubFor(Black).MakeMove(roomId, E7, E5));

            // Not a room member
            Assert.False(await _env.HubFor(Outsider).MakeMove(roomId, E2, E4));

            // Illegal move: a pawn three squares forward
            Assert.False(await _env.HubFor(White).MakeMove(roomId, E2, new Position(3, 4)));

            // No room with this ID
            Assert.False(await _env.HubFor(White).MakeMove("ZZZZZZZZ", E2, E4));

            Assert.Empty(_env.AllDeliveries);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public async Task MakeMove_BlankRoomId_ReturnsFalse(string? roomId)
        {
            await CreateStartedGameAsync();

            Assert.False(await _env.HubFor(White).MakeMove(roomId!, E2, E4));

            Assert.Empty(_env.AllDeliveries);
        }

        [Fact]
        public async Task MakeMove_NormalizesRoomId()
        {
            string roomId = await CreateStartedGameAsync();
            string sloppyRoomId = $"  {roomId.ToLowerInvariant()} ";

            Assert.True(await _env.HubFor(White).MakeMove(sloppyRoomId, E2, E4));

            // The message went to the same group the players joined:
            // FindRoom must normalize the ID for broadcasting too.
            OnlyMessage<AppliedMove>(White, nameof(IChessClient.MoveApplied));
            OnlyMessage<AppliedMove>(Black, nameof(IChessClient.MoveApplied));
        }

        [Fact]
        public async Task MakeMove_NumbersPliesInOrder()
        {
            string roomId = await CreateStartedGameAsync();

            Assert.True(await _env.HubFor(White).MakeMove(roomId, E2, E4));
            Assert.True(await _env.HubFor(Black).MakeMove(roomId, E7, E5));
            Assert.True(await _env.HubFor(White).MakeMove(roomId, D2, D4));

            AppliedMove[] seenByBlack = _env.ReceivedBy(Black)
                .Select(d => Assert.IsType<AppliedMove>(d.Payload))
                .ToArray();

            Assert.Equal([1, 2, 3], seenByBlack.Select(m => m.Ply));
            Assert.All(seenByBlack, m => Assert.Equal(1, m.GameNumber));
        }

#endregion

        #region Game end

        [Fact]
        public async Task Resign_BroadcastsGameFinishedToBothPlayers()
        {
            string roomId = await CreateStartedGameAsync();

            Assert.True(await _env.HubFor(Black).Resign(roomId));

            foreach (string player in new[] { White, Black })
            {
                GameResult result = OnlyMessage<GameResult>(
                    player, nameof(IChessClient.GameFinished));

                Assert.Equal(new GameResult(PieceColor.White, GameEndReason.Resignation), result);
            }
        }

        [Fact]
        public async Task OfferDraw_NotifiesOnlyOpponent()
        {
            string roomId = await CreateStartedGameAsync();

            Assert.True(await _env.HubFor(Black).OfferDraw(roomId));

            AssertOnlyMessageWithoutPayload(White, nameof(IChessClient.DrawOffered));

            // The offerer must not receive their own offer:
            // otherwise they would see the "opponent offers a draw" dialog themselves.
            Assert.Empty(_env.ReceivedBy(Black));
        }

        [Fact]
        public async Task ApplyDraw_BroadcastsDrawResultToBothPlayers()
        {
            string roomId = await CreateStartedGameAsync();
            Assert.True(await _env.HubFor(Black).OfferDraw(roomId));
            _env.ForgetDeliveries();

            Assert.True(await _env.HubFor(White).ApplyDraw(roomId));

            foreach (string player in new[] { White, Black })
            {
                GameResult result = OnlyMessage<GameResult>(
                    player, nameof(IChessClient.GameFinished));

                Assert.Equal(new GameResult(null, GameEndReason.DrawAgreement), result);
                Assert.True(result.IsDraw);
            }
        }

        [Fact]
        public async Task ApplyDraw_ByOfferingPlayer_IsRejectedAndSendsNothing()
        {
            string roomId = await CreateStartedGameAsync();
            Assert.True(await _env.HubFor(Black).OfferDraw(roomId));
            _env.ForgetDeliveries();

            Assert.False(await _env.HubFor(Black).ApplyDraw(roomId));

            Assert.Empty(_env.AllDeliveries);
        }

#endregion

        #region Rematch

        [Fact]
        public async Task OfferRematch_NotifiesOnlyOpponent()
        {
            string roomId = await CreateStartedGameAsync();
            Assert.True(await _env.HubFor(Black).Resign(roomId));
            _env.ForgetDeliveries();

            Assert.True(await _env.HubFor(Black).OfferRematch(roomId));

            AssertOnlyMessageWithoutPayload(White, nameof(IChessClient.RematchOffered));

            // The offerer must not receive their own offer
            Assert.Empty(_env.ReceivedBy(Black));
        }

        [Fact]
        public async Task AcceptRematch_BroadcastsGameStartedNumberTwo_AndPlyRestarts()
        {
            string roomId = await CreateStartedGameAsync();
            Assert.True(await _env.HubFor(White).MakeMove(roomId, E2, E4));
            Assert.True(await _env.HubFor(Black).Resign(roomId));
            Assert.True(await _env.HubFor(Black).OfferRematch(roomId));
            _env.ForgetDeliveries();

            Assert.True(await _env.HubFor(White).AcceptRematch(roomId));

            // A rematch is one server action and one message, the same as the first start
            foreach (string player in new[] { White, Black })
            {
                GameStartInfo start = OnlyMessage<GameStartInfo>(
                    player, nameof(IChessClient.GameStarted));

                Assert.Equal(2, start.GameNumber);
                Assert.True(start.Room.IsStarted);
                Assert.True(start.Clock.IsRunning);
            }

            _env.ForgetDeliveries();

            // Moves of the new game carry its number, and half-moves restart
            Assert.True(await _env.HubFor(White).MakeMove(roomId, D2, D4));

            AppliedMove move = OnlyMessage<AppliedMove>(Black, nameof(IChessClient.MoveApplied));
            Assert.Equal(2, move.GameNumber);
            Assert.Equal(1, move.Ply);
        }

#endregion

        #region Snapshot and disconnect

        [Fact]
        public async Task GetGameSnapshot_ReturnsGameNumberAndMoves_OnlyToPlayers()
        {
            string roomId = await CreateStartedGameAsync();
            Assert.True(await _env.HubFor(White).MakeMove(roomId, E2, E4));
            Assert.True(await _env.HubFor(Black).MakeMove(roomId, E7, E5));

            GameSnapshot? snapshot = _env.HubFor(Black).GetGameSnapshot(roomId);

            Assert.NotNull(snapshot);
            Assert.Equal(roomId, snapshot.RoomId);
            Assert.Equal(1, snapshot.GameNumber);
            Assert.True(snapshot.IsStarted);
            Assert.Equal(2, snapshot.Moves.Length);
            Assert.Equal(E2, snapshot.Moves[0].From);
            Assert.Equal(E5, snapshot.Moves[1].To);

            Assert.Null(_env.HubFor(Outsider).GetGameSnapshot(roomId));
        }

        [Fact]
        public async Task OnDisconnected_TellsRemainingPlayerThatOpponentIsOffline()
        {
            string roomId = await CreateStartedGameAsync();

            await _env.HubFor(Black).OnDisconnectedAsync(null);

            ChessRoomInfo info = OnlyMessage<ChessRoomInfo>(
                White, nameof(IChessClient.RoomUpdated));

            Assert.Equal(roomId, info.RoomId);
            Assert.True(info.WhiteOnline);
            Assert.False(info.BlackOnline);
        }

        [Fact]
        public async Task OnDisconnected_InLobby_GuestSeatStaysTakenButOffline()
        {
            string roomId = await CreateReadyRoomAsync();

            await _env.HubFor(Black).OnDisconnectedAsync(null);

            // The host sees "guest disconnected", not "waiting for an opponent"
            ChessRoomInfo info = OnlyMessage<ChessRoomInfo>(
                White, nameof(IChessClient.RoomUpdated));

            Assert.True(info.HasBlack);
            Assert.False(info.BlackOnline);

            // While the seat is held for the guest, a third player cannot join
            Assert.Null(await _env.HubFor(Outsider).JoinRoom(roomId));
        }

        [Fact]
        public async Task JoinRoom_AfterGuestSeatReleased_ThirdPlayerTakesBlack()
        {
            string roomId = await CreateReadyRoomAsync();
            await _env.HubFor(Black).OnDisconnectedAsync(null);

            Assert.True(_env.Rooms.TryGetRoom(roomId, out ChessRoom? room));
            _time.Advance(ChessRoom.GuestSeatGrace);
            Assert.True(room!.TryReleaseAbandonedGuest());
            _env.ForgetDeliveries();

            RoomJoinResult? third = await _env.HubFor(Outsider).JoinRoom(roomId);

            Assert.NotNull(third);
            Assert.Equal(PieceColor.Black, third.Color);

            ChessRoomInfo info = OnlyMessage<ChessRoomInfo>(
                White, nameof(IChessClient.RoomUpdated));
            Assert.True(info.HasBlack);
            Assert.True(info.BlackOnline);

            // The new guest is a full participant: the host can start the game
            Assert.True(await _env.HubFor(White).StartGame(roomId));
        }

#endregion

        #region Declines and counter-rematch

        [Fact]
        public async Task DeclineDraw_NotifiesOnlyOfferer()
        {
            string roomId = await CreateStartedGameAsync();
            Assert.True(await _env.HubFor(Black).OfferDraw(roomId));
            _env.ForgetDeliveries();

            Assert.True(await _env.HubFor(White).DeclineDraw(roomId));

            AssertOnlyMessageWithoutPayload(Black, nameof(IChessClient.DrawDeclined));
            Assert.Empty(_env.ReceivedBy(White));
        }

        [Fact]
        public async Task DeclineDraw_ByOffererOrWithoutOffer_IsRejectedAndSendsNothing()
        {
            string roomId = await CreateStartedGameAsync();

            Assert.False(await _env.HubFor(White).DeclineDraw(roomId));

            Assert.True(await _env.HubFor(Black).OfferDraw(roomId));
            _env.ForgetDeliveries();

            Assert.False(await _env.HubFor(Black).DeclineDraw(roomId));
            Assert.False(await _env.HubFor(Outsider).DeclineDraw(roomId));

            Assert.Empty(_env.AllDeliveries);
        }

        [Fact]
        public async Task OfferDraw_AfterOpponentMoved_CanBeOfferedAgain()
        {
            string roomId = await CreateStartedGameAsync();
            Assert.True(await _env.HubFor(White).MakeMove(roomId, E2, E4));
            Assert.True(await _env.HubFor(White).OfferDraw(roomId));

            // The opponent's move withdraws the offer...
            Assert.True(await _env.HubFor(Black).MakeMove(roomId, E7, E5));
            Assert.False(await _env.HubFor(Black).ApplyDraw(roomId));
            _env.ForgetDeliveries();

            // ...and a draw can be offered again
            Assert.True(await _env.HubFor(White).OfferDraw(roomId));
            AssertOnlyMessageWithoutPayload(Black, nameof(IChessClient.DrawOffered));
        }

        [Fact]
        public async Task DeclineRematch_NotifiesOnlyOfferer()
        {
            string roomId = await CreateStartedGameAsync();
            Assert.True(await _env.HubFor(Black).Resign(roomId));
            Assert.True(await _env.HubFor(Black).OfferRematch(roomId));
            _env.ForgetDeliveries();

            Assert.True(await _env.HubFor(White).DeclineRematch(roomId));

            AssertOnlyMessageWithoutPayload(Black, nameof(IChessClient.RematchDeclined));
            Assert.Empty(_env.ReceivedBy(White));
        }

        [Fact]
        public async Task DeclineRematch_ByOffererOrWithoutOffer_IsRejectedAndSendsNothing()
        {
            string roomId = await CreateStartedGameAsync();
            Assert.True(await _env.HubFor(Black).Resign(roomId));
            _env.ForgetDeliveries();

            Assert.False(await _env.HubFor(White).DeclineRematch(roomId));

            Assert.True(await _env.HubFor(Black).OfferRematch(roomId));
            _env.ForgetDeliveries();

            Assert.False(await _env.HubFor(Black).DeclineRematch(roomId));

            Assert.Empty(_env.AllDeliveries);
        }

        [Fact]
        public async Task OfferRematch_FromBothPlayers_BroadcastsGameStartedNumberTwo()
        {
            string roomId = await CreateStartedGameAsync();
            Assert.True(await _env.HubFor(Black).Resign(roomId));
            Assert.True(await _env.HubFor(Black).OfferRematch(roomId));
            _env.ForgetDeliveries();

            // Both pressed "Rematch": the second press is acceptance
            Assert.True(await _env.HubFor(White).OfferRematch(roomId));

            foreach (string player in new[] { White, Black })
            {
                GameStartInfo start = OnlyMessage<GameStartInfo>(
                    player, nameof(IChessClient.GameStarted));

                Assert.Equal(2, start.GameNumber);
                Assert.True(start.Room.IsStarted);
            }
        }

        [Fact]
        public async Task OfferRematch_DuringGame_IsRejectedAndSendsNothing()
        {
            string roomId = await CreateStartedGameAsync();
            Assert.True(await _env.HubFor(White).MakeMove(roomId, E2, E4));
            _env.ForgetDeliveries();

            Assert.False(await _env.HubFor(Black).OfferRematch(roomId));
            Assert.False(await _env.HubFor(White).OfferRematch(roomId));

            Assert.Empty(_env.AllDeliveries);

            // The game goes on: Black's move is accepted
            Assert.True(await _env.HubFor(Black).MakeMove(roomId, E7, E5));
        }

        [Fact]
        public async Task OfferRematch_InLobby_IsRejectedAndSendsNothing()
        {
            string roomId = await CreateReadyRoomAsync();

            Assert.False(await _env.HubFor(Black).OfferRematch(roomId));
            Assert.False(await _env.HubFor(White).OfferRematch(roomId));

            Assert.Empty(_env.AllDeliveries);
        }

#endregion

        #region New game

        [Fact]
        public async Task AcceptNewGame_SendsLobbyStateThenNewGameAccepted_ToBoth()
        {
            string roomId = await CreateStartedGameAsync();
            Assert.True(await _env.HubFor(Black).Resign(roomId));
            _env.ForgetDeliveries();

            Assert.True(await _env.HubFor(Black).OfferNewGame(roomId));
            AssertOnlyMessageWithoutPayload(White, nameof(IChessClient.NewGameOffered));
            Assert.Empty(_env.ReceivedBy(Black));
            _env.ForgetDeliveries();

            Assert.True(await _env.HubFor(White).AcceptNewGame(roomId));

            // Order matters: the client opens the settings on NewGameAccepted,
            // and by then it must already know the time was reset
            foreach (string player in new[] { White, Black })
            {
                IReadOnlyList<Delivery> received = _env.ReceivedBy(player);

                Assert.Equal(
                    [nameof(IChessClient.RoomUpdated), nameof(IChessClient.NewGameAccepted)],
                    received.Select(d => d.Message));

                ChessRoomInfo info = Assert.IsType<ChessRoomInfo>(received[0].Payload);
                Assert.Null(info.TimeControl);
                Assert.False(info.IsStarted);
            }
        }

        [Fact]
        public async Task DeclineNewGame_NotifiesOnlyOfferer()
        {
            string roomId = await CreateStartedGameAsync();
            Assert.True(await _env.HubFor(Black).Resign(roomId));
            Assert.True(await _env.HubFor(Black).OfferNewGame(roomId));
            _env.ForgetDeliveries();

            Assert.True(await _env.HubFor(White).DeclineNewGame(roomId));

            AssertOnlyMessageWithoutPayload(Black, nameof(IChessClient.NewGameDeclined));
            Assert.Empty(_env.ReceivedBy(White));
        }

        #endregion
    }
}
