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

    // When the guest disconnected in the lobby. null: the guest is online, never joined,
    // or left after the start (then the seat is kept for good).
    private DateTimeOffset? _blackLeftAt;
    private DateTimeOffset? _abandonedSince;

    // How long a guest seat left in the lobby waits for the guest to return.
    // Client auto-reconnect retries after 0, 2, 10 and 30 s, about 42 s in total.
    public static readonly TimeSpan GuestSeatGrace = TimeSpan.FromSeconds(45);
    // How long an empty room lives: a lobby, and a room with a started game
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

            // Repeated call from the same connection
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

            // Restore an existing seat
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

            // New player: free seats only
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

            // Checkmate, stalemate and draws by rule (material, 50 moves, repetition)
            GameResult? result = Game.GetResult() is { } end
                ? FinishLocked(end)
                : null;

            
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

    public ChessRoomInfo GetInfo(string roomId)
    {
        lock (_sync)
        {
            return BuildInfoLocked(roomId);
        }
    }

    // The Locked suffix: call only while holding _sync; does not take the lock itself
    private ChessRoomInfo BuildInfoLocked(string roomId) =>
        new ChessRoomInfo(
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
            BlackConnectionId is not null);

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

                // The guest seat is freed only in the lobby: after the start
                // the guest's pieces stay on the board, and the guest can always come back.
                if (_phase == GamePhase.Lobby)
                    _blackLeftAt = _time.GetUtcNow();

                return true;
            }

            return false;
        }
    }

    // Frees the guest seat if the guest left the lobby and did not return
    // within the grace period. true: the seat was freed just now (exactly once),
    // and the room's players need a RoomUpdated.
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
            // Only room members can read the state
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

    // Only a player of this room can write to the chat, in any phase:
    // in the lobby, during the game and after it.
    public ChatMessage? TryCreateChatMessage(string connectionId, string? text)
    {
        string trimmed = text?.Trim() ?? "";

        if (trimmed.Length is 0 or > ChatMessage.MaxLength)
            return null;

        lock (_sync)
        {
            if (_closed || ColorOf(connectionId) is not { } from)
                return null;

            return new ChatMessage(from, trimmed, _time.GetUtcNow());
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

            // A counter-offer counts as acceptance
            if (_rematchOfferedBy == Opposite(offeredBy))
            {
                start = StartLocked(roomId);
                return null;
            }
            if (_rematchOfferedBy is not null)   // already offered by this player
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

    // The single start of any game, the first one and a rematch.
    // Call only while holding _sync, with _timeSettings already set.
    private GameStartInfo StartLocked(string roomId)
    {
        // A game always starts from a clean state:
        // new board, new clocks, no old results or offers.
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

        return new GameStartInfo(BuildInfoLocked(roomId), _gameNumber, _clock.GetSnapshot());
    }

    // The only place where a game ends. Call only while holding _sync.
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

            ClockSnapshot clock = _clock.GetSnapshot();   // recalculates the remaining time

            if (clock.WhiteMilliseconds > 0 && clock.BlackMilliseconds > 0)
                return null;

            PieceColor loser = clock.WhiteMilliseconds <= 0
                ? PieceColor.White
                : PieceColor.Black;

            // No mating material: a draw, not a win
            return FinishLocked(Game.TimeoutResult(loser));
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