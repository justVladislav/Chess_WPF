using Chess.Core.Models;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Chess.Wpf.Services;

public sealed record SavedRoomSession(
    string RoomId,
    PieceColor Color,
    string RejoinToken
);

// Sessions for Rejoin after a restart: %LOCALAPPDATA%\ChessWpf\Sessions.
// The token is encrypted with DPAPI: only the same Windows user
// on the same computer can read it.
public static class RoomSessionStore
{
    // How long a file lives without updates. A room both players left
    // is deleted after ChessRoom.GameGrace (10 minutes), so a token older
    // than a day is almost certainly dead.
    public static readonly TimeSpan MaxAge = TimeSpan.FromDays(1);

    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData),
        "ChessWpf",
        "Sessions");

    // Extra DPAPI entropy: another program of the same user
    // calling Unprotect without it does not get the token
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("ChessWpf.RejoinToken");

    // What the file holds. The token is stored encrypted only.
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

    // The room is gone or the server rejected the token: the file is not needed
    public static void Delete(
        string roomId,
        PieceColor color)
    {
        string path = PathFor(roomId, color);

        if (File.Exists(path))
            File.Delete(path);
    }

    // null: no session, an old-format file (plain-text token)
    // or one encrypted by another user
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

    // On client start: remove files not updated for longer than MaxAge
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
                // File in use: remove it on the next start
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
