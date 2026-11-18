using Chess.Core.AppConstants;
using Chess.Core.Models;
using System.Diagnostics;
using System.Security.Cryptography;

namespace Chess.Server;


public sealed class ChessRoom
{
    private readonly object _sync = new();
    public ChessGame Game { get; private set; } = new();
    public string? WhiteConnectionId { get;  private set; }
    public string? BlackConnectionId { get;  private set; }
    private string? _whiteToken;
    private string? _blackToken;
    private TimeControl? _timeSettings;
    private ChessRoomClock? _clock; 
    private GameResult? _gameResult;
    private GameMode? _configuredMode;
    private PieceColor? _drawOfferedBy;
    private PieceColor? _rematchOfferedBy;
    private int _gameNumber;  
    private GamePhase _phase = GamePhase.Lobby;
    private static PieceColor Opposite(PieceColor color) =>
    color == PieceColor.White ? PieceColor.Black : PieceColor.White;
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
    public AppliedMove? TryMakeMove(
    string connectionId,
    Position from,
    Position to,
    PieceType? promotion = null)
    {
        if (from.Row is < 0 or > 7 ||
            from.Column is < 0 or > 7 ||
            to.Row is < 0 or > 7 ||
            to.Column is < 0 or > 7)
            return null;

        lock (_sync)
        {
            PieceColor? playerColor = ColorOf(connectionId);

            if (playerColor is null)
                return null;

            var piece = Game.Board.Squares[from.Row, from.Column];

            if (piece is null || piece.Color != playerColor.Value)
                return null;

            if (_phase != GamePhase.Playing || _clock is null)
                return null;

            bool moveMade = _clock.TryMakeTimedMove(
                playerColor.Value,
                () => Game.TryMove(from, to, promotion));

            if (!moveMade) return null;

            GameResult? result = Game.GetStatus() switch
            {
                GameStatus.Checkmate => FinishLocked(new GameResult(playerColor, GameEndReason.Checkmate)),
                GameStatus.Stalemate => FinishLocked(new GameResult(null, GameEndReason.Stalemate)),
                _ => null
            };

            
            return new AppliedMove(_gameNumber,
                        Game.Board.MoveHistory.Count,
                        from,
                        to,
                        _clock.GetSnapshot(),
                        result,
                        promotion
                        );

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
            if (_phase != GamePhase.Lobby)
                return false;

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
        lock(_sync)
        {
            return _timeSettings;
        }
        
    }  

    public ChessRoomInfo GetInfo(string roomId)
    {
        lock (_sync)
        {
            return BuildInfoLocked(roomId);
        }
    }

    private ChessRoomInfo BuildInfoLocked(string roomId)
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
                _phase == GamePhase.Playing,
                WhiteConnectionId is not null,
                BlackConnectionId is not null

            );
        }
    }

    public GameStartInfo? TryStartGame(string connectionId, string roomId)
    {
        lock (_sync)
        {
            if (_phase != GamePhase.Lobby
                || connectionId != WhiteConnectionId 
                || BlackConnectionId is null 
                || _timeSettings is null 
                || _clock is null)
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
                time,
                Game.Board.MoveHistory.ToArray(),
                _gameNumber,
                _phase,
                _gameResult,
                _clock?.GetSnapshot());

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
            if (_phase != GamePhase.Playing || ColorOf(connectionId) is not { } loser)
                return null;

            return FinishLocked(new GameResult(Opposite(loser), GameEndReason.Resignation));
        }
    }



    public string? TryOfferDraw(string connectionId)
    {
        lock (_sync)
        {
            if (_phase != GamePhase.Playing 
                ||                
                _drawOfferedBy is not null)
                return null;

            if (ColorOf(connectionId) is not { } offeredBy)
                return null;

            string? opponentId = offeredBy == PieceColor.White
                ? BlackConnectionId
                : WhiteConnectionId;

            if (opponentId is null)
                return null;

            _drawOfferedBy = offeredBy;  
            return opponentId;
        }
    }

    public GameResult? TryAcceptDraw(string connectionId)
    {
        lock (_sync)
        {
            if (_phase != GamePhase.Playing 
                ||               
                _drawOfferedBy is null)
                return null;

            PieceColor? respondingColor = ColorOf(connectionId);

            if (respondingColor is null ||
                respondingColor == _drawOfferedBy)
                return null;

            return FinishLocked(new GameResult(null, GameEndReason.DrawAgreement));
        }
    }

    public bool TryDeclineDraw(string connectionId)
    {
        lock (_sync)
        {
            if (_phase != GamePhase.Playing 
                ||                
                _drawOfferedBy is null)
                return false;

            PieceColor? respondingColor = ColorOf(connectionId);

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
            if (_phase != GamePhase.Finished ||
                _rematchOfferedBy is not null)
                return null;

            if (ColorOf(connectionId) is not { } offeredBy)
                return null;

            string? opponentId = offeredBy == PieceColor.White
                    ? BlackConnectionId
                    : WhiteConnectionId;

            if (opponentId is null)
                return null;

            _rematchOfferedBy = offeredBy;   
            return opponentId;
        }
    }


    public GameStartInfo? TryAcceptRematch(string connectionId, string roomId)
    {
        lock (_sync)
        {
            if (_phase != GamePhase.Finished 
                || _rematchOfferedBy is null 
                || _timeSettings is null)
                return null;

            PieceColor? responding = ColorOf(connectionId);

            if (responding is null || responding == _rematchOfferedBy)
                return null;

            return StartLocked(roomId);
        }
    }


    public bool TryDeclineRematch(string connectionId)
    {
        lock (_sync)
        {
            if (_phase != GamePhase.Finished ||
                _rematchOfferedBy is null ||
                _timeSettings is null)
                return false;

            PieceColor? respondingColor = ColorOf(connectionId);

            if (respondingColor is null ||
                respondingColor == _rematchOfferedBy)
                return false;

            _rematchOfferedBy = null;

            return true;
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
        _phase = GamePhase.Playing;
        _clock.Start();        
        _gameNumber++;

        // GetInfo берёт тот же lock повторно — для Monitor это допустимо.
        return new GameStartInfo(GetInfo(roomId), _gameNumber, _clock.GetSnapshot());
    }

    // Единственное место, где партия заканчивается. Вызывать только под lock (_sync).
    private GameResult FinishLocked(GameResult result)
    {
        _phase = GamePhase.Finished;
        _gameResult = result;
        _drawOfferedBy = null;
        _clock?.Stop();
        return result;
    }



}