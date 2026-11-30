using CommunityToolkit.Mvvm.ComponentModel;
using System.Diagnostics;
using Chess.Core.Models;

using System.Windows.Threading;

namespace Chess.Wpf.Models
{
    
    public partial class ChessClock : ObservableObject    {
        
        private TimeSpan _whiteRemaining;
        private TimeSpan _blackRemaining;

        [ObservableProperty]
        private TimeSpan _whiteTime;

        [ObservableProperty]
        private TimeSpan _blackTime;
        private PieceColor _activePlayer = PieceColor.White;
        private bool _serverControlled;
        private bool _expired;
        private double _incrementSeconds;

        // Local game: a player ran out of time. The argument is the loser.
        // Not raised online: there the server keeps time (ClockWatcher).
        public event Action<PieceColor>? TimeExpired;

        public bool IsExpired => _expired;

        public ChessClock(int minutes, int?  seconds)
        {
            _whiteRemaining = TimeSpan.FromMinutes(minutes);
            _blackRemaining = TimeSpan.FromMinutes(minutes);

            WhiteTime = _whiteRemaining;
            BlackTime = _blackRemaining;
           
            if(seconds is not null)
                _incrementSeconds = (double)seconds;
            else { _incrementSeconds = 0; }

            _timer.Tick += OnTimerTick;
        }


        private readonly Stopwatch _stopwatch = new();
        private readonly DispatcherTimer _timer = new()
        {
            Interval = TimeSpan.FromMilliseconds(200)
        };
     

        public void SwitchPlayer()
        {
            if (_serverControlled || _expired)
                return;

            _stopwatch.Stop();

            if (_activePlayer == PieceColor.White)
            {
                _whiteRemaining =
                _whiteRemaining - _stopwatch.Elapsed
                + TimeSpan.FromSeconds(_incrementSeconds);
                WhiteTime = _whiteRemaining;
            }               
            else
            {
                _blackRemaining =
                 _blackRemaining - _stopwatch.Elapsed
                 + TimeSpan.FromSeconds(_incrementSeconds);
                BlackTime = _blackRemaining;
            }


            _activePlayer = _activePlayer == PieceColor.White
                ? PieceColor.Black
                : PieceColor.White;

            _stopwatch.Restart();
        }

        private void OnTimerTick(object? sender, EventArgs e)
        {
            TimeSpan remaining;
            if (_activePlayer == PieceColor.White)
            {
                remaining = _whiteRemaining - _stopwatch.Elapsed;
                WhiteTime = remaining > TimeSpan.Zero
                ? remaining
                : TimeSpan.Zero;
            }
            else
            {
                remaining = _blackRemaining - _stopwatch.Elapsed;
                BlackTime = remaining > TimeSpan.Zero
                ? remaining
                : TimeSpan.Zero;
            }

            CheckExpired();
        }

        // Check the flag right now, without waiting for the next tick.
        // The board calls this before a local move: a move made after
        // the flag fell (between ticks) must not go through.
        // true: the active player's time is up (the event is raised once).
        public bool CheckExpired()
        {
            if (_serverControlled)
                return false;

            if (_expired)
                return true;

            TimeSpan remaining = _activePlayer == PieceColor.White
                ? _whiteRemaining - _stopwatch.Elapsed
                : _blackRemaining - _stopwatch.Elapsed;

            if (remaining > TimeSpan.Zero)
                return false;

            _expired = true;

            if (_activePlayer == PieceColor.White)
                WhiteTime = TimeSpan.Zero;
            else
                BlackTime = TimeSpan.Zero;

            Stop();
            TimeExpired?.Invoke(_activePlayer);
            return true;
        }

        public void ApplyServerSnapshot(ClockSnapshot snapshot)
        {
            _serverControlled = true;

            _whiteRemaining = TimeSpan.FromMilliseconds(
                Math.Max(0, snapshot.WhiteMilliseconds));

            _blackRemaining = TimeSpan.FromMilliseconds(
                Math.Max(0, snapshot.BlackMilliseconds));

            _activePlayer = snapshot.ActivePlayer;

            WhiteTime = _whiteRemaining;
            BlackTime = _blackRemaining;

            if (snapshot.IsRunning)
            {
                _stopwatch.Restart();
                _timer.Start();
            }
            else
            {
                Stop();
            }
        }
        public void Start()
        {
            _stopwatch.Start();
            _timer.Start();
        }

        public void Stop()
        {
            _stopwatch.Reset();           
            _timer.Stop();
        }
    }
}
