using Chess.Core.AppConstants;
using Chess.Core.Models;
using System.Diagnostics;
using System.Security.Cryptography;

namespace Chess.Server;

public sealed class ChessRoom
{
    private readonly object _sync = new();
    public ChessGame Game { get; set; } = new();
    public string? WhiteConnectionId { get; private set; }
    public string? BlackConnectionId { get; private set; }
    private string? _whiteToken;
    private string? _blackToken;
    private TimeControl? _timeSettings;
    private ChessRoomClock? _clock;
    private bool _isStarted;
    private GameResult? _gameResult;
    private GameMode? _configuredMode;
    private PieceColor? _drawOfferedBy;
    private PieceColor? _rematchOfferedBy;
    private int _gameNumber;
    private PieceColor? ColorOf(string connectionId) =>
    connectionId == WhiteConnectionId ? PieceColor.White :
    connectionId == BlackConnectionId ? PieceColor.Black :
    null;


    public RoomJoinResult? TryJoin(
        string connectionId,
        string? rejoinToken,
        out string? previousConnectionId)
    {
        lock (_sync)
        {
            previousConnectionId = null;

            // Повторный вызов с того же соединения
            if (WhiteConnectionId == connectionId &&
                _whiteToken is not null)
            {
                return new(PieceColor.White, _whiteToken, true);
            }

            if (BlackConnectionId == connectionId &&
                _blackToken is not null)
            {
                return new(PieceColor.Black, _blackToken, true);
            }

            // Восстановление существующего места
            if (!string.IsNullOrWhiteSpace(rejoinToken))
            {
                if (rejoinToken == _whiteToken)
                {
                    previousConnectionId = WhiteConnectionId;
                    WhiteConnectionId = connectionId;

                    return new(
                        PieceColor.White, _whiteToken!, true);
                }

                if (rejoinToken == _blackToken)
                {
                    previousConnectionId = BlackConnectionId;
                    BlackConnectionId = connectionId;

                    return new(
                        PieceColor.Black, _blackToken!, true);
                }

                return null;
            }

            // Новый игрок: только свободное место
            if (_whiteToken is null)
            {
                _whiteToken = GenerateToken();
                WhiteConnectionId = connectionId;

                return new(
                    PieceColor.White, _whiteToken, false);
            }

            if (_blackToken is null)
            {
                _blackToken = GenerateToken();
                BlackConnectionId = connectionId;

                return new(
                    PieceColor.Black, _blackToken, false);
            }

            return null;
        }
    }
    public bool TryMakeMove(
    string connectionId,
    Position from,
    Position to)
    {
        if (from.Row is < 0 or > 7 ||
            from.Column is < 0 or > 7 ||
            to.Row is < 0 or > 7 ||
            to.Column is < 0 or > 7)
            return false;

        lock (_sync)
        {
            PieceColor? playerColor =
                connectionId == WhiteConnectionId ? PieceColor.White :
                connectionId == BlackConnectionId ? PieceColor.Black :
                null;

            if (playerColor is null)
                return false;

            var piece = Game.Board.Squares[from.Row, from.Column];

            if (piece is null || piece.Color != playerColor.Value)
                return false;

            if (!_isStarted || _clock is null)
                return false;

            return _clock.TryMakeTimedMove(
                playerColor.Value,
                () => Game.TryMove(from, to));
        }
    }   

    public bool TryConfigureTime(
        string connectionId,
        GameMode mode,
        int minutes,
        int incrementSeconds)
    {
        lock (_sync)
        {
            if (connectionId != WhiteConnectionId)
                return false;

            if (_timeSettings is not null)
                return false;

            if (minutes <= 0 || incrementSeconds < 0)
                return false;

            if (Game.Board.MoveHistory.Count > 0)
                return false;           

            _timeSettings = new TimeControl(
            minutes,
            incrementSeconds);

            _configuredMode = mode;

            _clock = new ChessRoomClock(
            minutes,
            incrementSeconds);

            return true;
            
        }
    }

    public TimeControl ? TryGetConfiguredTime()
    {       
        return _timeSettings;
    }  

    public ChessRoomInfo GetInfo(string roomId)
    {
        lock (_sync)
        {
            return new ChessRoomInfo(
                roomId,
                WhiteConnectionId is not null,
                BlackConnectionId is not null,
                _timeSettings is null
                    ? null
                    : new TimeControl(
                        _timeSettings.Minutes,
                        _timeSettings.IncrementSeconds),
                _configuredMode,
                _isStarted,                
                WhiteConnectionId is not null,
                BlackConnectionId is not null
            
            );
        }
    }

    public GameStartInfo? TryStartGame(string connectionId, string roomId)
    {
        lock (_sync)
        {
            if (_isStarted || connectionId != WhiteConnectionId ||
                BlackConnectionId is null || _timeSettings is null || _clock is null)
                return null;

            return StartLocked(roomId);
        }
    }


    private static string GenerateToken()
    {
        return Convert.ToHexString(
            RandomNumberGenerator.GetBytes(32));
    }

    public bool MarkDisconnected(string connectionId)
    {
        lock (_sync)
        {
            if (WhiteConnectionId == connectionId)
            {
                WhiteConnectionId = null;
                return true;
            }

            if (BlackConnectionId == connectionId)
            {
                BlackConnectionId = null;
                return true;
            }

            return false;
        }
    }

    public GameSnapshot? TryGetSnapshot(
    string connectionId,
    string roomId)
    {
        lock (_sync)
        {
            // Состояние доступно только участникам комнаты
            if (connectionId != WhiteConnectionId &&
                connectionId != BlackConnectionId)
            {
                return null;
            }

            TimeControl? time = _timeSettings is null
                ? null
                : new TimeControl(
                    _timeSettings.Minutes,
                    _timeSettings.IncrementSeconds);

            return new GameSnapshot(
                roomId,
                _isStarted,
                time,
                Game.Board.MoveHistory.ToArray()
            );
        }
    }

    public ClockSnapshot? TryGetClockSnapshot(string connectionId)
    {
        lock (_sync)
        {
            if (connectionId != WhiteConnectionId &&
                connectionId != BlackConnectionId)
                return null;

            return _clock?.GetSnapshot();
        }
    }

    public GameResult? TryResign(string connectionId)
    {
        lock (_sync)
        {
            if (!_isStarted || _gameResult is not null)
                return null;

            PieceColor? resigningColor =
                connectionId == WhiteConnectionId ? PieceColor.White :
                connectionId == BlackConnectionId ? PieceColor.Black :
                null;

            if (resigningColor is null)
                return null;

            // Зафиксировать результат партии
            // Остановить _clock
            // Вернуть GameResult
            _gameResult = new GameResult(false, resigningColor);
            StopClock();
            return _gameResult;
        }
    }

    public void StopClock()
    {
        _isStarted = false;
        _clock?.Stop();
    }

    public string? TryOfferDraw(string connectionId)
    {
        lock (_sync)
        {
            if (!_isStarted ||
                _gameResult is not null ||
                _drawOfferedBy is not null)
                return null;

            if (connectionId == WhiteConnectionId &&
                BlackConnectionId is not null)
            {
                _drawOfferedBy = PieceColor.White;
                return BlackConnectionId;
            }

            if (connectionId == BlackConnectionId &&
                WhiteConnectionId is not null)
            {
                _drawOfferedBy = PieceColor.Black;
                return WhiteConnectionId;
            }

            return null;
        }
    }

    public GameResult? TryAcceptDraw(string connectionId)
    {
        lock (_sync)
        {
            if (!_isStarted ||
                _gameResult is not null ||
                _drawOfferedBy is null)
                return null;

            PieceColor? respondingColor =
                connectionId == WhiteConnectionId ? PieceColor.White :
                connectionId == BlackConnectionId ? PieceColor.Black :
                null;

            if (respondingColor is null ||
                respondingColor == _drawOfferedBy)
                return null;

            _gameResult = new GameResult(true, respondingColor.Value);

            _drawOfferedBy = null;
            _clock?.Stop();

            return _gameResult;
        }
    }

    public bool TryDeclineDraw(string connectionId)
    {
        lock (_sync)
        {
            if (!_isStarted ||
                _gameResult is not null ||
                _drawOfferedBy is null)
                return false;

            PieceColor? respondingColor =
                connectionId == WhiteConnectionId ? PieceColor.White :
                connectionId == BlackConnectionId ? PieceColor.Black :
                null;

            if (respondingColor is null ||
                respondingColor == _drawOfferedBy)
                return false;

            _drawOfferedBy = null;

            return true;
        }
    }

    public string? TryOfferRematch(string connectionId)
    {
        lock (_sync)
        {
            if (_gameResult is null ||
                _rematchOfferedBy is not null)
                return null;

            if (connectionId == WhiteConnectionId &&
                BlackConnectionId is not null)
            {
                _rematchOfferedBy = PieceColor.White;
                return BlackConnectionId;
            }

            if (connectionId == BlackConnectionId &&
                WhiteConnectionId is not null)
            {
                _rematchOfferedBy = PieceColor.Black;
                return WhiteConnectionId;
            }

            return null;
        }
    }

    //public bool TryAcceptRematch(string connectionId)
    //{
    //    lock (_sync)
    //    {
    //        if (_gameResult is null ||
    //            _rematchOfferedBy is null ||
    //            _timeSettings is null)
    //            return false;

    //        PieceColor? respondingColor =
    //            connectionId == WhiteConnectionId ? PieceColor.White :
    //            connectionId == BlackConnectionId ? PieceColor.Black :
    //            null;

    //        if (respondingColor is null ||
    //            respondingColor == _rematchOfferedBy)
    //            return false;

    //        ResetGame();
    //        return true;
    //    }
    //}

    public GameStartInfo? TryAcceptRematch(string connectionId, string roomId)
    {
        lock (_sync)
        {
            if (_gameResult is null || _rematchOfferedBy is null || _timeSettings is null)
                return null;

            PieceColor? responding = ColorOf(connectionId);

            if (responding is null || responding == _rematchOfferedBy)
                return null;

            return StartLocked(roomId);
        }
    }

    // Единый старт любой партии — и первой, и реванша.
    // Вызывать только под lock (_sync), когда _timeSettings уже задан.
    private GameStartInfo StartLocked(string roomId)
    {
        // Партия всегда начинается с чистого состояния:
        // новая доска, новые часы, никаких старых результатов и предложений.
        Game = new ChessGame();
        _clock = new ChessRoomClock(
            _timeSettings!.Minutes, _timeSettings.IncrementSeconds ?? 0);
        _gameResult = null;
        _drawOfferedBy = null;
        _rematchOfferedBy = null;

        _clock.Start();
        _isStarted = true;
        _gameNumber++;

        // GetInfo берёт тот же lock повторно — для Monitor это допустимо.
        return new GameStartInfo(GetInfo(roomId), _gameNumber, _clock.GetSnapshot());
    }


    public bool TryDeclineRematch(string connectionId)
    {
        lock (_sync)
        {
            if (_gameResult is null ||
                _rematchOfferedBy is null ||
                _timeSettings is null)
                return false;

            PieceColor? respondingColor =
                connectionId == WhiteConnectionId ? PieceColor.White :
                connectionId == BlackConnectionId ? PieceColor.Black :
                null;

            if (respondingColor is null ||
                respondingColor == _rematchOfferedBy)
                return false;

            _rematchOfferedBy = null;

            return true;
        }
    }

}