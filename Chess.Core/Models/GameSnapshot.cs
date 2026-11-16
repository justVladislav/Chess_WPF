using Chess.Core.AppConstants;

namespace Chess.Core.Models;

// Фаза комнаты. Один и тот же тип используют сервер (ChessRoom) и клиент.
public enum GamePhase
{
    Lobby,      // игроки собираются, партия ещё не начиналась
    Playing,    // партия идёт
    Finished    // партия окончена, возможен реванш
}

public sealed record GameSnapshot(
    string RoomId,
    TimeControl? TimeControl,
    ChessMoveRecord[] Moves,
    int GameNumber,
    GamePhase Phase,
    GameResult? Result,      // не null только в фазе Finished
    ClockSnapshot? Clock)    // null, пока время не настроено
{
    // Раньше это был отдельный параметр. Теперь значение одно и выводится из фазы.
    public bool IsStarted => Phase == GamePhase.Playing;
}

