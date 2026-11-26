using Chess.Core.Models;

namespace Chess.Server;

public sealed class ChessRoomClock
{
    private TimeSpan _whiteRemaining;
    private TimeSpan _blackRemaining;
    private readonly TimeSpan _increment;
    private PieceColor _activePlayer = PieceColor.White;
    private long _lastTimestamp;
    private bool _isRunning;

    // Источник времени: на сервере системный, в тестах — ручной
    private readonly TimeProvider _time;

    public ChessRoomClock(int minutes, int incrementSeconds, TimeProvider? time = null)
    {
        _time = time ?? TimeProvider.System;
        _whiteRemaining = TimeSpan.FromMinutes(minutes);
        _blackRemaining = TimeSpan.FromMinutes(minutes);
        _increment = TimeSpan.FromSeconds(incrementSeconds);
    }

    public void Start()
    {
        if (_isRunning)
            return;

        _lastTimestamp = _time.GetTimestamp();
        _isRunning = true;
    }

    public void Pause()
    {
        UpdateElapsed();
        _isRunning = false;
    }

    private void UpdateElapsed()
    {
        if (!_isRunning)
            return;

        long now = _time.GetTimestamp();

        TimeSpan elapsed =
            _time.GetElapsedTime(_lastTimestamp, now);

        if (_activePlayer == PieceColor.White)
        {
            _whiteRemaining -= elapsed;

            if (_whiteRemaining <= TimeSpan.Zero)
            {
                _whiteRemaining = TimeSpan.Zero;
                _isRunning = false;
            }
        }
        else
        {
            _blackRemaining -= elapsed;

            if (_blackRemaining <= TimeSpan.Zero)
            {
                _blackRemaining = TimeSpan.Zero;
                _isRunning = false;
            }
        }

        _lastTimestamp = now;
    }

    public bool SwitchPlayer(PieceColor player)
    {
        UpdateElapsed();

        if (!_isRunning || _activePlayer != player)
            return false;

        if (player == PieceColor.White)
            _whiteRemaining += _increment;
        else
            _blackRemaining += _increment;

        _activePlayer = player == PieceColor.White
            ? PieceColor.Black
            : PieceColor.White;

        _lastTimestamp = _time.GetTimestamp();

        return true;
    }

    public ClockSnapshot GetSnapshot()
    {
        UpdateElapsed();

        return new ClockSnapshot(
            (long)_whiteRemaining.TotalMilliseconds,
            (long)_blackRemaining.TotalMilliseconds,
            _activePlayer,
            _isRunning,
            _time.GetUtcNow()
        );
    }

    public bool TryMakeTimedMove(
    PieceColor player,
    Func<bool> makeMove)
    {
        UpdateElapsed();

        if (!_isRunning || _activePlayer != player)
            return false;

        // Проверяем и выполняем шахматный ход
        if (!makeMove())
            return false;

        // Ход принят — начисляем инкремент
        if (player == PieceColor.White)
            _whiteRemaining += _increment;
        else
            _blackRemaining += _increment;

        _activePlayer = player == PieceColor.White
            ? PieceColor.Black
            : PieceColor.White;

        _lastTimestamp = _time.GetTimestamp();

        return true;
    }

    public void Stop()
    {
        _isRunning = false;
    }
}