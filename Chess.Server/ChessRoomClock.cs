using Chess.Core.Models;
using System.Diagnostics;

public sealed class ChessRoomClock
{
    private TimeSpan _whiteRemaining;
    private TimeSpan _blackRemaining;
    private readonly TimeSpan _increment;
    private PieceColor _activePlayer = PieceColor.White;
    private long _lastTimestamp;
    private bool _isRunning;

    public ChessRoomClock(int minutes, int incrementSeconds)
    {
        _whiteRemaining = TimeSpan.FromMinutes(minutes);
        _blackRemaining = TimeSpan.FromMinutes(minutes);
        _increment = TimeSpan.FromSeconds(incrementSeconds);
    }

    public void Start()
    {
        if (_isRunning)
            return;

        _lastTimestamp = Stopwatch.GetTimestamp();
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

        long now = Stopwatch.GetTimestamp();

        TimeSpan elapsed =
            Stopwatch.GetElapsedTime(_lastTimestamp, now);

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

        _lastTimestamp = Stopwatch.GetTimestamp();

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
            DateTimeOffset.UtcNow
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

        _lastTimestamp = Stopwatch.GetTimestamp();

        return true;
    }

    public void Stop()
    {
        _isRunning = false;
    }
}