using Chess.Core.Models;
using Chess.Server;
using Chess.Tests.Support;
using Chess.Wpf.Services;
using Chess.Wpf.ViewModels;

namespace Chess.Tests
{
    // Room chat: who can write, what the server lets through
    public class ChessRoomChatTests
    {
        private const string White = "client-white";
        private const string Black = "client-black";
        private const string Outsider = "client-outsider";
        private const string RoomId = "TESTROOM";

        private readonly ManualTimeProvider _time = new();

        private ChessRoom CreateLobby()
        {
            var room = new ChessRoom(_time);

            Assert.NotNull(room.TryJoin(White, null, out _));
            Assert.NotNull(room.TryJoin(Black, null, out _));
            Assert.True(room.TryConfigureTime(White, GameMode.Blitz, 3, 0));

            return room;
        }

        [Fact]
        public void Player_GetsMessage_WithOwnColor_TrimmedText_AndServerTime()
        {
            var room = CreateLobby();

            ChatMessage? fromWhite = room.TryCreateChatMessage(White, "  hello  ");
            ChatMessage? fromBlack = room.TryCreateChatMessage(Black, "hi");

            Assert.Equal(new ChatMessage(PieceColor.White, "hello", _time.GetUtcNow()), fromWhite);
            Assert.Equal(PieceColor.Black, fromBlack?.From);
        }

        [Fact]
        public void Chat_Works_InLobby_DuringGame_AndAfterGame()
        {
            var room = CreateLobby();
            Assert.NotNull(room.TryCreateChatMessage(White, "lobby"));

            Assert.NotNull(room.TryStartGame(White, RoomId));
            Assert.NotNull(room.TryCreateChatMessage(Black, "playing"));

            Assert.NotNull(room.TryResign(Black));
            Assert.NotNull(room.TryCreateChatMessage(White, "finished"));
        }

        [Fact]
        public void Outsider_CannotWrite()
        {
            var room = CreateLobby();

            Assert.Null(room.TryCreateChatMessage(Outsider, "hello"));
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void EmptyMessage_IsRejected(string? text)
        {
            var room = CreateLobby();

            Assert.Null(room.TryCreateChatMessage(White, text));
        }

        [Fact]
        public void MessageLongerThanLimit_IsRejected_LimitItselfIsAccepted()
        {
            var room = CreateLobby();

            Assert.NotNull(room.TryCreateChatMessage(White, new string('a', ChatMessage.MaxLength)));
            Assert.Null(room.TryCreateChatMessage(White, new string('a', ChatMessage.MaxLength + 1)));
        }
    }

    // The hub forwards a message to both players of the room, the author included
    public class ChessHubChatTests
    {
        private const string White = "conn-white";
        private const string Black = "conn-black";
        private const string Outsider = "conn-outsider";

        private readonly FakeHubEnvironment _env = new(new ManualTimeProvider());

        private async Task<string> CreateRoomAsync()
        {
            string roomId = _env.HubFor(White).CreateRoom();

            Assert.NotNull(await _env.HubFor(White).JoinRoom(roomId));
            Assert.NotNull(await _env.HubFor(Black).JoinRoom(roomId));

            _env.ForgetDeliveries();
            return roomId;
        }

        [Fact]
        public async Task SendChatMessage_ReachesBothPlayers()
        {
            string roomId = await CreateRoomAsync();

            Assert.True(await _env.HubFor(Black).SendChatMessage(roomId, "good luck"));

            foreach (string player in new[] { White, Black })
            {
                Delivery delivery = Assert.Single(_env.ReceivedBy(player));
                Assert.Equal(nameof(IChessClient.ChatReceived), delivery.Message);

                var message = Assert.IsType<ChatMessage>(delivery.Payload);
                Assert.Equal(PieceColor.Black, message.From);
                Assert.Equal("good luck", message.Text);
            }
        }

        [Fact]
        public async Task SendChatMessage_FromOutsider_IsRejected_AndNotDelivered()
        {
            string roomId = await CreateRoomAsync();

            Assert.False(await _env.HubFor(Outsider).SendChatMessage(roomId, "spam"));
            Assert.Empty(_env.AllDeliveries);
        }

        [Fact]
        public async Task SendChatMessage_ToUnknownRoom_IsRejected()
        {
            await CreateRoomAsync();

            Assert.False(await _env.HubFor(White).SendChatMessage("NOROOM", "hello"));
            Assert.Empty(_env.AllDeliveries);
        }
    }

    // Chat through a real server and two MainWindowViewModels without windows
    [Collection(OnlineCollection.Name)]
    public class ChatViewModelTests : IDisposable
    {
        private readonly ChessServerFixture _server;
        private readonly UiThread _ui = new();
        private readonly List<ChessConnectionService> _connections = new();

        public ChatViewModelTests(ChessServerFixture server)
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

        private MainWindowViewModel NewPlayer()
        {
            var connection = new ChessConnectionService(_server.HubUrl);
            _connections.Add(connection);

            return new MainWindowViewModel(connection, new FakeDialogService());
        }

        private static async Task EnterRoomAsync(MainWindowViewModel host, MainWindowViewModel guest)
        {
            host.Setup.SelectedMode = GameSessionMode.Online;
            await host.Setup.CreateRoomCommand.ExecuteAsync(null);
            Assert.NotNull(host.Setup.RoomId);

            guest.Setup.SelectedMode = GameSessionMode.Online;
            guest.Setup.RoomIdInput = host.Setup.RoomId!;
            await guest.Setup.JoinRoomCommand.ExecuteAsync(null);
            Assert.Equal(host.Setup.RoomId, guest.Setup.RoomId);
        }

        [Fact]
        public Task Message_AppearsAtBothPlayers_AsYouAndAsColor() =>
            OnUiAsync(async () =>
            {
                MainWindowViewModel white = NewPlayer();
                MainWindowViewModel black = NewPlayer();

                await EnterRoomAsync(white, black);

                Assert.True(white.Chat.IsAvailable);
                Assert.True(black.Chat.IsAvailable);

                white.Chat.Draft = "  hi there ";
                await white.Chat.SendCommand.ExecuteAsync(null);

                await _ui.WaitUntilAsync(
                    () => white.Chat.Messages.Count == 1 && black.Chat.Messages.Count == 1,
                    "message reached both players");

                ChatLine mine = white.Chat.Messages[0];
                ChatLine theirs = black.Chat.Messages[0];

                Assert.Equal(("You", "hi there", true), (mine.Author, mine.Text, mine.IsMine));
                Assert.Equal(("White", "hi there", false), (theirs.Author, theirs.Text, theirs.IsMine));
                Assert.Equal(string.Empty, white.Chat.Draft);
            });

        [Fact]
        public Task Chat_IsUnavailable_OutsideOnlineRoom_AndCannotSend() =>
            OnUiAsync(() =>
            {
                MainWindowViewModel player = NewPlayer();

                player.Chat.Draft = "hello";

                Assert.False(player.Chat.IsAvailable);         // local mode
                Assert.False(player.Chat.SendCommand.CanExecute(null));

                player.Setup.SelectedMode = GameSessionMode.Online;

                Assert.False(player.Chat.IsAvailable);         // online, but no room
                Assert.False(player.Chat.SendCommand.CanExecute(null));

                return Task.CompletedTask;
            });

        [Fact]
        public Task LeavingRoom_ClearsChat() =>
            OnUiAsync(async () =>
            {
                MainWindowViewModel white = NewPlayer();
                MainWindowViewModel black = NewPlayer();

                await EnterRoomAsync(white, black);

                black.Chat.Draft = "bye";
                await black.Chat.SendCommand.ExecuteAsync(null);

                await _ui.WaitUntilAsync(
                    () => white.Chat.Messages.Count == 1,
                    "message reached White");

                white.Setup.LeaveRoom();

                Assert.Empty(white.Chat.Messages);
                Assert.False(white.Chat.IsAvailable);
            });
    }
}
