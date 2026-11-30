using Chess.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Chess.Wpf.Services;

namespace Chess.Wpf.ViewModels;

public enum GameSessionState
{
    Setup,
    Playing,
    Finished
}   
public partial class GameSetupViewModel : ObservableObject
{
    private readonly ChessConnectionService _connection;

    [ObservableProperty]
    private string? _titleText;
    private string? ConfiguredModeAndTime;

    [ObservableProperty]
    private GameSessionMode selectedMode = GameSessionMode.Local;

    [ObservableProperty]
    private string roomIdInput = string.Empty;

    [ObservableProperty]
    private string? roomId;

    [ObservableProperty]
    private PieceColor? playerColor;

    [ObservableProperty]
    private bool hasBlack;

    [ObservableProperty]
    private bool isTimeConfigured;

    [ObservableProperty]
    private bool isStarted;

    [ObservableProperty]
    private bool isBusy;

    [ObservableProperty]
    private string statusText = "Choose game mode";
    public bool IsOnlineSelected
    {
        get => SelectedMode == GameSessionMode.Online;

        set
        {
            SelectedMode = value
                ? GameSessionMode.Online
                : GameSessionMode.Local;
        }
    }

    [ObservableProperty]
    private bool isJoinSelected;

    [ObservableProperty]
    private bool isGameModeSelected;

    public bool IsOnline => SelectedMode == GameSessionMode.Online;

    public bool IsHost => IsOnline && PlayerColor == PieceColor.White;

    public bool IsGuest => IsOnline && PlayerColor == PieceColor.Black;

    public bool CanChangeMode => RoomId is null && !IsBusy;

    public bool CanCreateOrJoin =>
        IsOnline && RoomId is null && !IsBusy;

    public bool CanPickTime =>
        SelectedMode == GameSessionMode.Local ||
        (IsHost && !IsTimeConfigured && !IsStarted);

    public bool CanStartGame =>
        IsHost && HasBlack && IsTimeConfigured &&
        !IsStarted && !IsBusy;

    public event Action<GameStartInfo>? SessionReady;
    public event Action<TimeControl>? SessionReadyLocal;
    public event Action<GameSnapshot>? SessionResumed;

    // Number of the last game SessionReady was already raised for.
    private int _currentGameNumber;

    public GameSetupViewModel(ChessConnectionService connection)
    {
        _connection = connection;        
        // The connection service raises events on the UI thread,
        // so no Dispatcher is needed here.
        _connection.RoomUpdated += ApplyRoomInfo;
        _connection.GameStarted += OnGameStarted;

        _connection.DrawDeclined += () =>
        {
            string playerTag = PlayerColor == PieceColor.White ? "Black" : "White";
            StatusText = $"{playerTag} Player has Declined a Draw!";

        };

        _connection.RematchDeclined += () =>
        {
            string playerTag = PlayerColor == PieceColor.White ? "Black" : "White";
            StatusText = $"{playerTag} Player has Declined a Rematch!";
        };

        _connection.NewGameDeclined += () =>
        {
            string playerTag = PlayerColor == PieceColor.White ? "Black" : "White";
            StatusText = $"{playerTag} Player has Declined a New Game!";
        };

        _connection.ConnectionLost += () =>
        {
            StatusText = "Connection lost, reconnecting…";
        };

        _connection.ConnectionRestored += () =>
        {
            StatusText = "Connection restored, rejoining the room…";
        };

        _connection.Reconnected += () =>
        {
            StatusText = $"Rejoined room {RoomId}";
        };

        _connection.ConnectionClosed += () =>
        {
            StatusText = $"Connection to the server closed. Rejoin room {RoomId}?";
        };


    }

    partial void OnSelectedModeChanged(GameSessionMode value)
    {
        OnPropertyChanged(nameof(IsOnlineSelected));
        RefreshFlags();
    }

    partial void OnRoomIdChanged(string? value)
        => RefreshFlags();

    partial void OnPlayerColorChanged(PieceColor? value)
        => RefreshFlags();

    partial void OnHasBlackChanged(bool value)
        => RefreshFlags();

    partial void OnIsTimeConfiguredChanged(bool value)
        => RefreshFlags();

    partial void OnIsStartedChanged(bool value)
        => RefreshFlags();

    partial void OnIsBusyChanged(bool value)
        => RefreshFlags();

    private void RefreshFlags()
    {
        OnPropertyChanged(nameof(IsOnline));
        OnPropertyChanged(nameof(IsHost));
        OnPropertyChanged(nameof(IsGuest));
        OnPropertyChanged(nameof(CanChangeMode));
        OnPropertyChanged(nameof(CanCreateOrJoin));
        OnPropertyChanged(nameof(CanPickTime));
        OnPropertyChanged(nameof(CanStartGame));
    }

    [RelayCommand]
    private async Task CreateRoomAsync()
    {
        if (!CanCreateOrJoin)
            return;

        IsBusy = true;

        try
        {
            await _connection.ConnectAsync();

            string id = await _connection.CreateRoomAsync();

            PieceColor? color =
                await _connection.JoinRoomAsync(id);

            if (color is null)
            {
                StatusText = "Could not join created room";
                return;
            }

            RoomId = id;
            PlayerColor = color;

            StatusText = $"Room created: {id}";

            TitleText = $"Player: {PlayerColor.ToString()}";

            var info = await _connection.GetRoomInfoAsync(id);

            if (info is not null)
                ApplyRoomInfo(info);
        }
        catch (Exception ex)
        {
            StatusText = $"Connection error: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task JoinRoomAsync()
    {
        if (!CanCreateOrJoin)
            return;

        string id = RoomIdInput.Trim().ToUpperInvariant();

        if (string.IsNullOrEmpty(id))
        {
            StatusText = "Enter Room ID";
            return;
        }

        IsBusy = true;

        try
        {
            await _connection.ConnectAsync();

            PieceColor? color =
                await _connection.JoinRoomAsync(id);

            if (color is null)
            {
                StatusText = "Room unavailable or full";
                return;
            }

            RoomId = id;
            PlayerColor = color;
            TitleText = $"Player: {PlayerColor.ToString()}";

            var info = await _connection.GetRoomInfoAsync(id);

            if (info is not null)
                ApplyRoomInfo(info);

            StatusText = $"Joined room {id} as {color}";
        }
        catch (Exception ex)
        {
            StatusText = $"Connection error: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    // The room disappeared from the server: a room can be created or joined again
    public void LeaveRoom()
    {
        RoomId = null;
        PlayerColor = null;
        HasBlack = false;
        IsTimeConfigured = false;
        IsStarted = false;
        TitleText = null;

        // Otherwise the first game of a new room (number 1) would count as a repeat
        _currentGameNumber = 0;

        StatusText = "Room closed. Create a new room or join another";
    }

    public void StartLocal(TimeControl time)
    {
        if (SelectedMode != GameSessionMode.Local)
            return;

        SessionReadyLocal?.Invoke(time);
    }

    // The single entry into a new game, the first one and a rematch.
    private void OnGameStarted(GameStartInfo start)
    {
        if (start.Room.RoomId != RoomId)
            return;

        // The room state comes in the same message,
        // no separate RoomUpdated is needed at start.
        ApplyRoomInfo(start.Room);

        if (start.GameNumber == _currentGameNumber ||
            start.Room.TimeControl is null)
            return;                       // repeat of an already handled message

        _currentGameNumber = start.GameNumber;
        SessionReady?.Invoke(start);
    }



    public async Task<bool> ConfigureTimeAsync(GameSettings? settings)
    {
        if (!IsHost || RoomId is null || settings is null)
            return false;

        try
        {
            var time = settings.TimeControl;          

            bool accepted = await _connection.ConfigureTimeAsync(
                RoomId,
                settings.Mode,
                time.Minutes,
                time.IncrementSeconds ?? 0);

            if (!accepted)
                StatusText = "Server rejected time settings";

            return accepted;
        }
        catch (Exception ex)
        {
            StatusText = $"Configuration error: {ex.Message}";
            return false;
        }
    }

    [RelayCommand]
    public async Task StartGameAsync()
    {
        if (!CanStartGame || RoomId is null)
            return;

        IsBusy = true;

        try
        {
            bool accepted =
                await _connection.StartGameAsync(RoomId);

            if (!accepted)
                StatusText = "Server rejected game start";
        }
        catch (Exception ex)
        {
            StatusText = $"Start error: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ApplyRoomInfo(ChessRoomInfo info)
    {
        if (info.RoomId != RoomId)
            return;

        HasBlack = info.HasBlack;
        IsTimeConfigured = info.TimeControl is not null;

        if (info.TimeControl is { } time)
        {
            ConfiguredModeAndTime =
                $"Mode: {info.Mode}, " +
                $"Time: {time.Minutes} | " +
                $"{time.IncrementSeconds ?? 0}, " +
                $"RoomID: {info.RoomId}";
        }
        else
        {
            ConfiguredModeAndTime =
                $"RoomID: {info.RoomId} | Waiting for settings...";
        }

        TitleText = $"Player: {PlayerColor}, {ConfiguredModeAndTime}";

        // Check disconnects only for taken seats.
        // While a game runs both seats are taken.
        bool whiteDisconnected =
            !info.WhiteOnline && (info.HasWhite || info.IsStarted);

        bool blackDisconnected =
            !info.BlackOnline && (info.HasBlack || info.IsStarted);

        if (whiteDisconnected && blackDisconnected)
        {
            StatusText = "Both players disconnected";
            return;
        }

        if (whiteDisconnected)
        {
            StatusText = "White player disconnected. Waiting for reconnection...";
            return;
        }

        if (blackDisconnected)
        {
            StatusText = "Black player disconnected. Waiting for reconnection...";
            return;
        }  

        IsStarted = info.IsStarted;

        if (IsStarted)
        {
            StatusText = "Game started";
        }
        else
        {            
            StatusText = "Game stopped";
        }

        StatusText = IsHost
            ? !HasBlack
                ? "Waiting for opponent"
                : !IsTimeConfigured
                    ? "Choose time control"
                    : "Ready to start"
            : IsTimeConfigured
                ? "Waiting for White to start"
                : "Waiting for host settings";
    }

    [RelayCommand]
    private Task RejoinWhiteAsync()
    => RejoinSessionAsync(PieceColor.White);

    [RelayCommand]
    private Task RejoinBlackAsync()
        => RejoinSessionAsync(PieceColor.Black);

    private async Task RejoinSessionAsync(PieceColor color)
    {
        if (!CanCreateOrJoin)
            return;

        string id = RoomIdInput.Trim().ToUpperInvariant();

        SavedRoomSession? saved;

        try
        {
            saved = RoomSessionStore.Load(id, color);
        }
        catch (Exception ex)
        {
            StatusText = $"Invalid session: {ex.Message}";
            return;
        }

        if (saved is null)
        {
            StatusText = $"No saved {color} session";
            return;
        }

        IsBusy = true;

        try
        {
            await _connection.ConnectAsync();

            PieceColor? restoredColor =
                await _connection.JoinRoomAsync(
                    id,
                    saved.RejoinToken);

            if (restoredColor != color)
            {
                // The server rejected the token: no room or the seat is taken. The file is no longer needed.
                if (restoredColor is null)
                    RoomSessionStore.Delete(id, color);

                StatusText = "Session recovery rejected";
                return;
            }

            RoomId = id;
            PlayerColor = restoredColor;

            var info = await _connection.GetRoomInfoAsync(id);

            if (info is not null)
                ApplyRoomInfo(info);

            StatusText = $"Rejoined room {id} as {color}";

            GameSnapshot? snapshot =
                    await _connection.GetGameSnapshotAsync(id);

            if (snapshot is null)
            {
                StatusText = "Could not load game state";
                return;
            }

            if (snapshot.Phase != GamePhase.Lobby)
            {
                if (snapshot.TimeControl is null)
                {
                    StatusText = "Missing game time settings";
                    return;
                }

                SessionResumed?.Invoke(snapshot);
            }

        }
        catch (Exception ex)
        {
            StatusText = $"Recovery error: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }
}