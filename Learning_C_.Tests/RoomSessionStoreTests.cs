using Chess.Core.Models;
using Learning_C_.Services;

namespace Learning_C_.Tests
{
    // D5: файлы сессий в %LOCALAPPDATA%\LearningChess\Sessions.
    // Номера комнат случайные, каждый тест убирает за собой.
    public class RoomSessionStoreTests
    {
        private static string NewRoomId() =>
            Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();

        [Fact]
        public void Token_IsEncryptedOnDisk_AndLoadsBack()
        {
            string roomId = NewRoomId();
            const string token = "rejoin-token-visible-in-plain-text";

            try
            {
                RoomSessionStore.Save(roomId, PieceColor.White, token);

                Assert.DoesNotContain(token, File.ReadAllText(RoomSessionStore.PathFor(roomId, PieceColor.White)));
                Assert.Equal(token, RoomSessionStore.Load(roomId, PieceColor.White)?.RejoinToken);
            }
            finally
            {
                RoomSessionStore.Delete(roomId, PieceColor.White);
            }
        }

        [Fact]
        public void OldPlainTextFile_IsTreatedAsNoSession()
        {
            string roomId = NewRoomId();
            string path = RoomSessionStore.PathFor(roomId, PieceColor.Black);

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, $$"""{"RoomId":"{{roomId}}","Color":1,"RejoinToken":"old"}""");

                Assert.Null(RoomSessionStore.Load(roomId, PieceColor.Black));
            }
            finally
            {
                RoomSessionStore.Delete(roomId, PieceColor.Black);
            }
        }

        [Fact]
        public void DeleteStale_RemovesOnlyOldFiles()
        {
            string oldRoom = NewRoomId();
            string freshRoom = NewRoomId();

            try
            {
                RoomSessionStore.Save(oldRoom, PieceColor.White, "old");
                RoomSessionStore.Save(freshRoom, PieceColor.White, "fresh");

                File.SetLastWriteTimeUtc(
                    RoomSessionStore.PathFor(oldRoom, PieceColor.White),
                    DateTime.UtcNow - RoomSessionStore.MaxAge - TimeSpan.FromHours(1));

                RoomSessionStore.DeleteStale();

                Assert.Null(RoomSessionStore.Load(oldRoom, PieceColor.White));
                Assert.NotNull(RoomSessionStore.Load(freshRoom, PieceColor.White));
            }
            finally
            {
                RoomSessionStore.Delete(oldRoom, PieceColor.White);
                RoomSessionStore.Delete(freshRoom, PieceColor.White);
            }
        }
    }
}
