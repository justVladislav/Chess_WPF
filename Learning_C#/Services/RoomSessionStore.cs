using Chess.Core.Models;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Learning_C_.Services;

public sealed record SavedRoomSession(
    string RoomId,
    PieceColor Color,
    string RejoinToken
);

// Сессии для Rejoin после перезапуска: %LOCALAPPDATA%\LearningChess\Sessions.
// Токен хранится зашифрованным через DPAPI (D5): прочитать его может только
// тот же пользователь Windows на том же компьютере.
public static class RoomSessionStore
{
    // Сколько живёт файл без обновления. Комната, из которой ушли оба игрока,
    // удаляется через ChessRoom.GameGrace (10 минут) — токен старше суток
    // почти наверняка мёртв.
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(1);

    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData),
        "LearningChess",
        "Sessions");

    // Дополнительный «ключ» DPAPI: чужая программа того же пользователя,
    // вызвав Unprotect без него, токен не получит
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("LearningChess.RejoinToken");

    // Что лежит в файле. Токен — только в зашифрованном виде.
    private sealed record StoredSession(string RoomId, PieceColor Color, string ProtectedToken);

    public static string PathFor(
        string roomId,
        PieceColor color)
    {
        roomId = roomId.Trim().ToUpperInvariant();

        if (roomId.Length != 8 ||
            roomId.Any(c => !Uri.IsHexDigit(c)))
        {
            throw new ArgumentException("Invalid Room ID");
        }

        return Path.Combine(Folder, $"{roomId}_{color}.json");
    }

    public static void Save(
        string roomId,
        PieceColor color,
        string token)
    {
        Directory.CreateDirectory(Folder);

        byte[] encrypted = ProtectedData.Protect(
            Encoding.UTF8.GetBytes(token), Entropy, DataProtectionScope.CurrentUser);

        var stored = new StoredSession(roomId, color, Convert.ToBase64String(encrypted));

        File.WriteAllText(PathFor(roomId, color), JsonSerializer.Serialize(stored));
    }

    // Комнаты больше нет или сервер отверг токен: файл не нужен
    public static void Delete(
        string roomId,
        PieceColor color)
    {
        string path = PathFor(roomId, color);

        if (File.Exists(path))
            File.Delete(path);
    }

    // null — сессии нет, файл старого формата (токен открытым текстом)
    // или его зашифровал другой пользователь
    public static SavedRoomSession? Load(
        string roomId,
        PieceColor color)
    {
        string path = PathFor(roomId, color);

        if (!File.Exists(path))
            return null;

        try
        {
            StoredSession? stored =
                JsonSerializer.Deserialize<StoredSession>(File.ReadAllText(path));

            if (stored?.ProtectedToken is not string protectedToken)
                return null;

            byte[] token = ProtectedData.Unprotect(
                Convert.FromBase64String(protectedToken), Entropy, DataProtectionScope.CurrentUser);

            return new SavedRoomSession(stored.RoomId, stored.Color, Encoding.UTF8.GetString(token));
        }
        catch (Exception ex) when (ex is JsonException or FormatException or CryptographicException)
        {
            return null;
        }
    }

    // При запуске клиента: убрать файлы, которые не обновлялись дольше MaxAge
    public static void DeleteStale()
    {
        if (!Directory.Exists(Folder))
            return;

        DateTime border = DateTime.UtcNow - MaxAge;

        foreach (string path in Directory.EnumerateFiles(Folder, "*.json"))
        {
            try
            {
                if (File.GetLastWriteTimeUtc(path) < border)
                    File.Delete(path);
            }
            catch (IOException)
            {
                // Файл занят — уберём при следующем запуске
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
