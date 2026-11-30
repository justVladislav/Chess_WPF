using Chess.Core.Models;

namespace Chess.Core.Models;

// Room phase. The server (ChessRoom) and the client use the same type.
public enum GamePhase
{
    Lobby,      // players are gathering, no game yet
    Playing,    // a game is in progress
    Finished    // the game is over, a rematch is possible
}

public sealed record GameSnapshot(
    string RoomId,
    TimeControl? TimeControl,
    ChessMoveRecord[] Moves,
    int GameNumber,
    GamePhase Phase,
    GameResult? Result,      // not null only in the Finished phase
    ClockSnapshot? Clock)    // null until the time control is set
{
    public bool IsStarted => Phase == GamePhase.Playing;
}

