using Chess.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel; 
using CommunityToolkit.Mvvm.Input;
using Chess.Wpf.Services;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;


namespace Chess.Wpf.ViewModels
{
    public enum GameSessionMode
    {
        Local,
        Online
    }

    public partial class ChessBoardViewModel : ObservableObject
    {

        private readonly IDialogService _dialogs;
        private ChessCellViewModel? _selectedCell;

        [ObservableProperty]
        private HistoryPanelViewModel _historyPanel = new();
        public ObservableCollection<ChessCellViewModel> DisplayCells
        { get; } = new();
        public ObservableCollection<ChessCellViewModel> ChessBoardCells
        { get; } = new();
        private readonly HashSet<PosAndIsAttackedCell> _visibleMoves = new();
        private ChessGame _game = new();

        // The game is over: no moves until the next one starts
        private bool _isFinished;

        // The connection to the server is lost: moves will not arrive, the board waits for a reconnect
        [ObservableProperty]
        private bool _isOffline;

        partial void OnIsOfflineChanged(bool value)
        {
            if (value)
                ClearSelection();
        }

        private readonly ChessConnectionService _connection;
        public event Action? ResignRequested;
        public event Action? DrawRequested;
        public event Action<GameResult>? GameEnded;

        // What to tell the player about their move: rejected by the server or not delivered
        public event Action<string>? StatusChanged;
        private int? _gameNumber;

        // Number of the game the board shows. null: a local game.
        public int? GameNumber => _gameNumber;

        // The server reported a state the board cannot apply by itself:
        // another game is running or the game is over. The session owner decides.
        public event Action<GameSnapshot>? SessionOutOfSync;

        public ChessBoardViewModel(ChessConnectionService connection, IDialogService dialogs)
        {
            _dialogs = dialogs;
            _connection = connection;            
            InitializeBoard();
            UpdatePerspective(PieceColor.White);
            
        }
        public GameSessionMode SessionMode { get; private set; }
                                            = GameSessionMode.Local;

        public void Start(
            int min,
            int? sec,
            int? currentGameNumber,
            GameSessionMode mode = GameSessionMode.Local)
        {

            ResetGame();

            _isFinished = false;
            IsOffline = false;
            _gameNumber = currentGameNumber;
            SessionMode = mode;

            // The previous game's clock must neither tick nor end the game
            if (HistoryPanel?.Clock is { } oldClock)
            {
                oldClock.TimeExpired -= OnLocalTimeExpired;
                oldClock.Stop();
            }

            // Locally two people share the board: "White" and "Black".
            // Online it matters which one is me: "You" and "Opponent".
            (string whiteName, string blackName) = mode != GameSessionMode.Online
                ? ("White", "Black")
                : _connection.CurrentPlayerColor == PieceColor.Black
                    ? ("Opponent", "You")
                    : ("You", "Opponent");

            HistoryPanel = new HistoryPanelViewModel(
            min,
            sec,
            startClock: mode == GameSessionMode.Local,
            whiteName,
            blackName);

            // Locally the client keeps time: the flag fell, the game is over.
            // Online the server sends the timeout result (ClockWatcher).
            if (mode == GameSessionMode.Local && HistoryPanel.Clock is { } clock)
                clock.TimeExpired += OnLocalTimeExpired;

            HistoryPanel.ResignRequested += () =>
                ResignRequested?.Invoke();

            HistoryPanel.DrawRequested += () =>
                DrawRequested?.Invoke();

            PieceColor perspective = mode == GameSessionMode.Online
                    ? _connection.CurrentPlayerColor ?? PieceColor.White
                    : PieceColor.White;

            UpdatePerspective(perspective);

        }

        public void FinishGame()
        {
            _isFinished = true;
            HistoryPanel?.Clock?.Stop();

            // The selected piece and move highlights are not needed after the game ends
            ClearSelection();
        }

        public void ResetGame()
        {
            _game = new ChessGame();
            RefreshCellsFromState();

            // Selection, move and check highlights of the previous game
            ClearSelection();
            UpdateCheckHighlight();
        }

        private void OnLocalTimeExpired(PieceColor loser)
        {
            if (_isFinished || SessionMode != GameSessionMode.Local)
                return;

            // No mating material: a draw, not a win
            GameEnded?.Invoke(_game.TimeoutResult(loser));
        }
        private void RefreshCellsFromState()
        {
            foreach (var cell in ChessBoardCells)
            {
                cell.Piece = _game.Board.Squares[
                    cell.Row, cell.Column];
            }
        }

        public void InitializeBoard()
        {
            ChessBoardCells.Clear();

            for (int row = 0; row < 8; row++)
            {
                for (int col = 0; col < 8; col++)
                {
                    bool isDark = (row + col) % 2 != 0;

                    var cell = new ChessCellViewModel
                    {
                        Row = row,
                        Column = col,

                        CellColor = isDark
                            ? Brushes.SaddleBrown
                            : Brushes.Bisque,

                        Piece = _game.Board.Squares[row, col]

                    };

                    ChessBoardCells.Add(cell);
                }
            }
        }

        [RelayCommand]
        private async Task SelectCell(ChessCellViewModel? cell)
        {
            if (cell is null)
                return;
           

            // First click
            if (_selectedCell is null)
            {
                if (cell.Piece is null)
                    return;

                if (!CanSelectPiece(cell.Piece))
                    return;

                _selectedCell = cell;
                cell.IsSelected = true;

                ShowLegalMoves(new Position(cell.Row, cell.Column));
                return;
            }

            var source = _selectedCell!; // tells the analyzer the value is not null

            // Clear the previous selection
            source.IsSelected = false;
            _selectedCell = null;

            // Second click on the same square
            if (ReferenceEquals(source, cell))
            {
                HideLegalMoves();
                return;
            }


            // Extra explicit check: the source square must still hold a piece
            var movingPiece = source.Piece;
            if (movingPiece is null)
                return;

            await TryMove(source, cell);

        }

        [RelayCommand]
        private async Task MovePiece(MoveRequest? move)
        {
            HideLegalMoves();

            if (move is null)
                return;

            if (move.Source.Piece is not ChessPiece movingPiece)
                return;

            if (!CanSelectPiece(movingPiece))
                return;

            await TryMove(move.Source, move.Target);

        }

        [RelayCommand]
        private async Task SelectCellForMove(ChessCellViewModel? cell)
        {
            HideLegalMoves();

            if (cell?.Piece is not ChessPiece piece)
                return;

            if (!CanSelectPiece(piece))
                return;

            ShowLegalMoves(new Position(cell.Row, cell.Column));
        }

        [RelayCommand]
        private void CancelSelect()
        {
            ClearSelection();
        }


        private async Task TryMove(
        ChessCellViewModel source,
        ChessCellViewModel target)
        {
            if (source.Piece is not ChessPiece movingPiece)
                return;

            var from = new Position(source.Row, source.Column);
            var to = new Position(target.Row, target.Column);

            HideLegalMoves();

            PieceType? promotion = null;

            if (ChessGame.IsPromotionMove(movingPiece, to) &&
                _game.GetLegalMoves(from)?.Any(m => m.pos == to) == true)
            {
                ChessGame gameBeforeDialog = _game;

                promotion = await _dialogs.ChoosePromotionAsync(movingPiece.Color);
                if (promotion is null)
                    return;                                              // dialog closed: no move

                // While the dialog was open the world may have changed: the game ended
                // (time, resignation), a new one started, or the board was rebuilt from a snapshot.
                if (_isFinished || IsOffline ||
                    !ReferenceEquals(gameBeforeDialog, _game) ||
                    !ReferenceEquals(source.Piece, movingPiece))
                    return;
            }

            if (SessionMode == GameSessionMode.Online)
            {
                if (_connection.CurrentRoomId is not string roomId)
                    return;

                try
                {
                    // The board does not change until MoveApplied: a rejected move breaks nothing
                    if (!await _connection.SendMoveAsync(roomId, from, to, promotion))
                        StatusChanged?.Invoke("Move rejected by server");
                }
                catch (Exception ex)
                {
                    ClientLog.Error(ex, "Send move");
                    StatusChanged?.Invoke($"Move not sent: {ex.Message}");

                    // While the move was in flight, server messages may have been lost too
                    await ResyncAsync();
                }

                return;
            }

            // Local. The flag may have fallen between timer ticks (or while
            // the promotion dialog was open): such a move no longer counts.
            if (HistoryPanel?.Clock?.CheckExpired() == true)
                return;

            if (_game.TryMove(from, to, promotion))
            {   
                UpdateAfterMove();                

                // Same rules as on the server: checkmate, stalemate and draws by rule
                if (_game.GetResult() is { } result)
                    GameEnded?.Invoke(result);

            }
        }

        private void UpdateCheckHighlight()
        {
            // Clear the previous check highlight
            foreach (var cell in ChessBoardCells)
            {
                cell.IsChecked = false;
            }

            // The core decides whether there is a check; the board only highlights the king
            foreach (var kingColor in new[]
            {
                    PieceColor.White,
                    PieceColor.Black
            })
            {
                if (!_game.IsInCheck(kingColor))
                    continue;

                var kingCell = ChessBoardCells.FirstOrDefault(c =>
                    c.Piece is { Type: PieceType.King } king &&
                    king.Color == kingColor);

                kingCell?.IsChecked = true;
            }
        }

        private void ShowLegalMoves(Position selectedPosition)
        {

            HideLegalMoves();
            _visibleMoves.Clear();

            var moves = _game.GetLegalMoves(selectedPosition);

            if (moves is not null && moves.Count > 0)
            {
                _visibleMoves.UnionWith(moves);

                foreach (var cell in DisplayCells)
                {
                    cell.IsLegalMove = _visibleMoves.Contains(new PosAndIsAttackedCell(
                        new Position(cell.Row, cell.Column), false));

                    cell.IsCellAttacked = _visibleMoves.Contains(new PosAndIsAttackedCell(
                        new Position(cell.Row, cell.Column), true));

                }
            }


            return;
        }

        private void HideLegalMoves()
        {

            foreach (var cell in ChessBoardCells)
            {
                cell.IsLegalMove = false;
                cell.IsCellAttacked = false;
            }

            return;
        }

        private void ClearSelection()
        {
            if (_selectedCell is not null)
                _selectedCell.IsSelected = false;

            _selectedCell = null;

            HideLegalMoves();
        }

        public async Task ApplyServerMoveAsync(AppliedMove move)
        {
            if (_gameNumber is not int currentGame)
                return;                                   // local game: not driven by the server

            if (move.GameNumber < currentGame)
                return;                                   // late message from a previous game

            bool expected =
                move.GameNumber == currentGame &&
                move.Ply == _game.Board.MoveHistory.Count + 1;

            if (!expected || !_game.TryMove(move.From, move.To, move.Promotion))
            {
                await ResyncAsync();                      // mismatch: take the state from the server
                return;
            }
     
            UpdateAfterMove();
            ApplyClockSnapshot(move.Clock);

            if (move.Result is not null)
                GameEnded?.Invoke(move.Result);

        }


        private bool CanSelectPiece(ChessPiece piece)
        {
            if (_isFinished || IsOffline)
                return false;

            if (piece.Color != _game.SideToMove)
                return false;

            if (SessionMode == GameSessionMode.Online)
                return _connection.CurrentPlayerColor == piece.Color;

            return true;
        }

        private void UpdatePerspective(PieceColor? color)
        {
            DisplayCells.Clear();

            if (color == PieceColor.Black)
                HistoryPanel?.IsBoardFlipped = true;

            var orderedCells = color == PieceColor.Black
                ? ChessBoardCells.Reverse()
                : ChessBoardCells.AsEnumerable();

            foreach (var cell in orderedCells)
                DisplayCells.Add(cell);
        }

        private void UpdateAfterMove()
        {
            RefreshCellsFromState();

            HistoryPanel?.AddMove(
                _game.Board.MoveHistory[^1]);

            ClearSelection();

            UpdateCheckHighlight();

            HistoryPanel?.Clock?.SwitchPlayer();
        }

        public void RestoreSnapshot(GameSnapshot snapshot)
        {
            ChessGame restoredGame = new ChessGame();

            foreach (ChessMoveRecord move in snapshot.Moves)
            {
                // Same entry as a live move: TryMove detects castling itself,
                // PromotedTo is null for every move except a promotion
                if (!restoredGame.TryMove(move.From, move.To, move.PromotedTo))
                {
                    throw new InvalidOperationException(
                        $"Cannot restore move: {move.From} -> {move.To}");
                }
            }       

            // Replace the game only after a successful Replay
            _game = restoredGame;

            HideLegalMoves();
            RefreshCellsFromState();
            RestoreHistory();

            if (snapshot.Clock is not null)
                ApplyClockSnapshot(snapshot.Clock);
        }

        private void RestoreHistory()
        {
            HistoryPanel?.WhiteMoves.Clear();
            HistoryPanel?.BlackMoves.Clear();

            foreach (var move in _game.Board.MoveHistory)
            {
                string notation = ChessMoveFormatter.Format(move);

                var moves = move.Color == PieceColor.White
                    ? HistoryPanel?.WhiteMoves
                    : HistoryPanel?.BlackMoves;

                moves?.Add($"{moves.Count + 1}) {notation}");
            }
        }

        public void ApplyClockSnapshot(ClockSnapshot snapshot)
        {
            HistoryPanel?.ApplyClockSnapshot(snapshot);
        }

        // Take the game state from the server. Called when a server move
        // does not match the board, and after an automatic reconnect.
        public async Task ResyncAsync()
        {
            if (SessionMode != GameSessionMode.Online ||
                _connection.CurrentRoomId is not string roomId)
                return;

            try
            {
                GameSnapshot? snapshot =
                    await _connection.GetGameSnapshotAsync(roomId);

                if (snapshot is null)
                    return;

                // Same game: the board fixes the position, history and clocks itself
                if (snapshot.GameNumber == _gameNumber)
                    RestoreSnapshot(snapshot);

                // Another game, or the game is over: this changes the session
                // and window state, so the session owner decides
                if (snapshot.GameNumber != _gameNumber || snapshot.Result is not null)
                    SessionOutOfSync?.Invoke(snapshot);
            }
            catch (Exception ex)
            {
                // The network may have dropped again, or the snapshot may not replay.
                // The board stays as it was; the next attempt comes with the next
                // opponent move or reconnect.
                Debug.WriteLine($"Resync failed: {ex.Message}");
            }
        }


    }
}

