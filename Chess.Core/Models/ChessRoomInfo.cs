using Chess.Core.AppConstants;

namespace Chess.Core.Models;


public sealed record ChessRoomInfo(
    string RoomId,
    bool HasWhite,
    bool HasBlack,
    TimeControl? TimeControl,
    GameMode? Mode,
    bool IsStarted,
    bool WhiteOnline,
    bool BlackOnline 
);