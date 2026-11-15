using System.Collections.Concurrent;
using Chess.Core.Models;

namespace Chess.Server;

public sealed class ChessRoomManager
{
    private readonly ConcurrentDictionary<string, ChessRoom> _rooms = new();

    public string CreateRoom()
    {
        while (true)
        {
            string roomId = Guid.NewGuid()
                .ToString("N")[..8]
                .ToUpperInvariant();

            if (_rooms.TryAdd(roomId, new ChessRoom()))
                return roomId;
        }
    }

    public bool TryGetRoom(string roomId, out ChessRoom? room)
    {
        return _rooms.TryGetValue(roomId, out room);
    }

    public List<(string RoomId, ChessRoom Room)>
    MarkDisconnected(string connectionId)
    {
        var affectedRooms =
            new List<(string, ChessRoom)>();

        foreach (var entry in _rooms)
        {
            if (entry.Value.MarkDisconnected(connectionId))
            {
                affectedRooms.Add(
                    (entry.Key, entry.Value));
            }
        }

        return affectedRooms;
    }

}