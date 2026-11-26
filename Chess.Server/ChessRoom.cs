using Chess.Core.AppConstants;
using Chess.Core.Models;
using System.Diagnostics;
using System.Security.Cryptography;

namespace Chess.Server;


public sealed class ChessRoom
{
    private readonly object _sync = new();
    private readonly TimeProvider _time;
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
    private PieceColor? _newGameOfferedBy;
    private int _gameNumber;
    private bool _closed;    
    private GamePhase _phase = GamePhase.Lobby;
    private static PieceColor Opposite(PieceColor color) =>
    color == PieceColor.White ? PieceColor.Black : PieceColor.White;
    private PieceColor? ColorOf(string connectionId) =>
    connectionId == WhiteConnectionId ? PieceColor.White :
    connectionId == BlackConnectionId ? PieceColor.Black :
    null;

    // Когда гость отключился в лобби. null — гость в сети, не входил
    // или ушёл уже после старта (тогда место за ним держится всегда).
    private DateTimeOffset? _blackLeftAt;
    private DateTimeOffset? _abandonedSince;

    // Сколько место ушедшего из лобби гостя ждёт его возвращения.
    // Автопереподключение клиента пробует через 0, 2, 10 и 30 с — всего около 42 с.
    public static readonly TimeSpan GuestSeatGrace = TimeSpan.FromSeconds(45);
    // Сколько живёт комната, в которой никого нет: лобби и комната с начатой партией
    public static readonly TimeSpan LobbyGrace = TimeSpan.FromSeconds(90);
    public static readonly TimeSpan GameGrace = TimeSpan.FromMinutes(10);

    public ChessRoom(TimeProvider? time = null)
    {
        _time = time ?? TimeProvider.System;
        _abandonedSince = _time.GetUtcNow();
    }

    public void CheckPlayersOnline()
    {   
        lock(_sync)
        {
            if (WhiteConnectionId is null 
                && BlackConnectionId is null)
            _abandonedSince = _time.GetUtcNow();
        }        
    }


    public RoomJoinResult? TryJoin(
        string connectionId,
        string? rejoinToken,
        out string? previousConnectionId)
    {
        lock (_sync)
        {

            previousConnectionId = null;
            if (_closed) return null;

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
                    _blackLeftAt = null;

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

            if (_drawOfferedBy is { } by && by != playerColor)
                _drawOfferedBy = null;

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

            //if (Game.Board.MoveHistory.Count > 0)
            //    return false;           

            _timeSettings = new TimeControl(
            minutes,
            incrementSeconds);

            _configuredMode = mode;

            _clock = new ChessRoomClock(
            minutes,
            incrementSeconds,
            _time);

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
                _whiteToken is not null,
                _blackToken is not null,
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

                // Место гостя освобождается только в лобби: после старта
                // за ним остаются его фигуры, и вернуться он должен всегда.
                if (_phase == GamePhase.Lobby)
                    _blackLeftAt = _time.GetUtcNow();

                return true;
            }

            return false;
        }
    }

    // Освобождает место гостя, если он ушёл из лобби и не вернулся
    // за grace. true — место освобождено сейчас (ровно один раз),
    // и игрокам комнаты нужно разослать RoomUpdated.
    public bool TryReleaseAbandonedGuest()
    {
        lock (_sync)
        {
            if (_phase != GamePhase.Lobby ||
                _blackToken is null ||
                BlackConnectionId is not null ||
                _blackLeftAt is not { } leftAt ||
                _time.GetUtcNow() - leftAt < GuestSeatGrace)
                return false;

            _blackToken = null;
            _blackLeftAt = null;
            return true;
        }
    }

    public bool TryReleaseAbandonedRoom()
    {
        lock (_sync)
        {
            TimeSpan grace = _phase == GamePhase.Lobby ? LobbyGrace : GameGrace;

            if (BlackConnectionId is not null
                || WhiteConnectionId is not null
                || _abandonedSince is not { } roomEmptySince
                || _time.GetUtcNow() - roomEmptySince < grace)
                return false;

            _closed = true;
            return true;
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

    public string? TryDeclineDraw(string connectionId)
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

            string? opponentId = respondingColor == PieceColor.White
                                            ? BlackConnectionId
                                            : WhiteConnectionId;

            _drawOfferedBy = null;

            return opponentId;
        }
    }

    public string? TryOfferRematch(string connectionId, string roomId, out GameStartInfo? start)
    {
        start = null;
        lock (_sync) 
        {

            if (_phase != GamePhase.Finished || _timeSettings is null)
                return null;

            if (ColorOf(connectionId) is not { } offeredBy)
                return null;

            // Встречное предложение — это согласие
            if (_rematchOfferedBy == Opposite(offeredBy))
            {
                start = StartLocked(roomId);
                return null;
            }
            if (_rematchOfferedBy is not null)   // уже предложил сам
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


    public string? TryDeclineRematch(string connectionId)
    {
        lock (_sync)
        {
            if (_phase != GamePhase.Finished ||
                _rematchOfferedBy is null ||
                _timeSettings is null)
                return null;

            PieceColor? respondingColor = ColorOf(connectionId);

            if (respondingColor is null ||
                respondingColor == _rematchOfferedBy)
                return null;

            string? opponentId = respondingColor == PieceColor.White
                                                    ? BlackConnectionId
                                                    : WhiteConnectionId;

            _rematchOfferedBy = null;
            return opponentId;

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
            _timeSettings!.Minutes, _timeSettings.IncrementSeconds ?? 0, _time);
        _gameResult = null;
        _drawOfferedBy = null;
        _rematchOfferedBy = null;
        _newGameOfferedBy = null;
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

  
    public GameResult? TryFinishOnTimeout()
    {
        lock (_sync)
        {
            if (_phase != GamePhase.Playing || _clock is null)
                return null;

            ClockSnapshot clock = _clock.GetSnapshot();   // внутри пересчитывает остаток

            if (clock.WhiteMilliseconds > 0 && clock.BlackMilliseconds > 0)
                return null;

            PieceColor loser = clock.WhiteMilliseconds <= 0
                ? PieceColor.White
                : PieceColor.Black;

            return FinishLocked(new GameResult(Opposite(loser), GameEndReason.Timeout));
        }
    }

    public string? TryOfferNewGame(string connectionId)
    {
        lock (_sync)
        {
            if (_phase != GamePhase.Finished
                ||
                _newGameOfferedBy is not null)
                return null;

            if (ColorOf(connectionId) is not { } offeredBy)
                return null;

            string? opponentId = offeredBy == PieceColor.White
                ? BlackConnectionId
                : WhiteConnectionId;

            if (opponentId is null)
                return null;

            _newGameOfferedBy = offeredBy;
            return opponentId;
        }
    }

    public bool TryAcceptNewGame(string connectionId)
    {
        lock(_sync)
        {   
            if (_phase != GamePhase.Finished
                ||
                _newGameOfferedBy is null)
                return false;

            if (ColorOf(connectionId) is not { } acceptedBy)
                return false;

            if (acceptedBy == _newGameOfferedBy)
                return false;

            _newGameOfferedBy = null;
            _timeSettings = null;
            _phase = GamePhase.Lobby;

            return true;
        }
    }

    public string? TryDeclineNewGame(string connectionId)
    {
        lock (_sync)
        {
            if (_phase != GamePhase.Finished
                ||
                _newGameOfferedBy is null)
                return null;

            if (ColorOf(connectionId) is not { } declinedBy)
                return null;

            if (declinedBy == _newGameOfferedBy)
                return null;

            _newGameOfferedBy = null;

            string? opponentId = declinedBy == PieceColor.White
                                        ? BlackConnectionId
                                        : WhiteConnectionId;

            return opponentId;
        }
    }

}