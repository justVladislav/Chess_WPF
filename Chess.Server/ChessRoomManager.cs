using System.Collections.Concurrent;
using Chess.Core.Models;

namespace Chess.Server;


public sealed class ChessRoomManager
{   
    
    private readonly ConcurrentDictionary<string, ChessRoom> _rooms = new();

    // ConnectionId → RoomId. На каждую комнату — две записи, по одной на игрока
    private readonly ConcurrentDictionary<string, string> _roomOfConnection = new();

    // Часы для всех комнат. В тестах — ManualTimeProvider, на сервере — системные
    private readonly TimeProvider _time;

    public ChessRoomManager(TimeProvider? time = null)
    {
        _time = time ?? TimeProvider.System;
    }

    public bool IsBoundToOtherRoom(string connectionId, string roomId) =>
    _roomOfConnection.TryGetValue(connectionId, out string? bound) && bound != roomId;
    public string CreateRoom()
    {
        while (true)
        {
            string roomId = Guid.NewGuid()
                .ToString("N")[..8]
                .ToUpperInvariant();

            if (_rooms.TryAdd(roomId, new ChessRoom(_time)))
                return roomId;
        }
    }

    public void DeleteRoom(string roomId)
    {
        _rooms.TryRemove(roomId, out _);
    }

    public bool TryGetRoom(string roomId, out ChessRoom? room)
    {
        return _rooms.TryGetValue(roomId, out room);
    }

    public (string RoomId, ChessRoom Room)? MarkDisconnected(string connectionId)
    {
        if (!_roomOfConnection.TryRemove(connectionId, out string? roomId) ||
            !_rooms.TryGetValue(roomId, out ChessRoom? room))
            return null;

        return room.MarkDisconnected(connectionId) ? (roomId, room) : null;
    }

    // Вызывать из хаба после успешного TryJoin
    public void Bind(string connectionId, string roomId, string? previousConnectionId)
    {
        // Переподключение: старое соединение комнате больше не принадлежит
        if (previousConnectionId is not null)
            _roomOfConnection.TryRemove(previousConnectionId, out _);

        _roomOfConnection[connectionId] = roomId;
    }

    public KeyValuePair<string, ChessRoom>[] Snapshot()
    {
        return _rooms.ToArray();
    }

}