using Chess.Core.AppConstants;

namespace Chess.Core.Models;

public sealed record GameSnapshot(
    string RoomId,
    bool IsStarted,
    TimeControl? TimeControl,
    ChessMoveRecord[] Moves
);
