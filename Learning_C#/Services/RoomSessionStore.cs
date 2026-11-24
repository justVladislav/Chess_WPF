using Chess.Core.Models;
using System.IO;
using System.Text.Json;

namespace Learning_C_.Services;

public sealed record SavedRoomSession(
    string RoomId,
    PieceColor Color,
    string RejoinToken
);

public static class RoomSessionStore
{
    private static readonly string Folder = Path.Combine(
        Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData),
        "LearningChess",
        "Sessions");

    private static string GetFilePath(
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

        var session = new SavedRoomSession(
            roomId, color, token);

        File.WriteAllText(
            GetFilePath(roomId, color),
            JsonSerializer.Serialize(session));
    }

    // Комнаты больше нет: файл с её токеном не нужен
    public static void Delete(
        string roomId,
        PieceColor color)
    {
        string path = GetFilePath(roomId, color);

        if (File.Exists(path))
            File.Delete(path);
    }

    public static SavedRoomSession? Load(
        string roomId,
        PieceColor color)
    {
        string path = GetFilePath(roomId, color);

        if (!File.Exists(path))
            return null;

        return JsonSerializer.Deserialize<SavedRoomSession>(
            File.ReadAllText(path));
    }
}