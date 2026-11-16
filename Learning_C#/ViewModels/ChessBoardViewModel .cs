using Chess.Core.AppConstants;
using Chess.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel; 
using CommunityToolkit.Mvvm.Input;
using Learning_C_.Services;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;


namespace Learning_C_.ViewModels
{
    public enum GameSessionMode
    {
        Local,
        Online
    }

    public partial class ChessBoardViewModel : ObservableObject
    {

        private ChessCellViewModel? _selectedCell;

        [ObservableProperty]
        private HistoryPanelViewModel _historyPanel = new();
        public ObservableCollection<ChessCellViewModel> DisplayCells
        { get; } = new();
        public ObservableCollection<ChessCellViewModel> ChessBoardCells
        { get; } = new();
        private readonly HashSet<PosAndIsAttackedCell> _visibleMoves = new();
        private ChessGame _game = new();
        public ChessBoardState chessBoardState => _game.Board;
        public ChessAttackMap chessAttackMap => _game.AttackMap;
        public ChessMoveService chessMoveService => _game.MoveService;
        public ChessRules chessRules => _game.Rules;
        private readonly ChessConnectionService _connection;
        public event Action? ResignRequested;
        public event Action? DrawRequested;
        private int? _gameNumber;

        // Номер партии, которую показывает доска. null — локальная партия.
        public int? GameNumber => _gameNumber;

        // Сервер сообщил состояние, которое доска не может применить сама:
        // идёт другая партия или партия уже окончена. Решает владелец сессии.
        public event Action<GameSnapshot>? SessionOutOfSync;

        public ChessBoardViewModel(ChessConnectionService connection)
        {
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

            Reset_Game();

            _gameNumber = currentGameNumber;            
            SessionMode = mode;

            HistoryPanel = new HistoryPanelViewModel(
            min,
            sec,
            startClock: mode == GameSessionMode.Local);

            HistoryPanel.ResignRequested += () =>
                ResignRequested?.Invoke();

            HistoryPanel.DrawRequested += () =>
                DrawRequested?.Invoke();

            PieceColor perspective = mode == GameSessionMode.Online
                    ? _connection.CurrentPlayerColor ?? PieceColor.White
                    : PieceColor.White;

            UpdatePerspective(perspective);

        }

        public void Finish_Game()       
        {
            
            HistoryPanel?.Clock?.Stop();
        }

        public void Reset_Game()
        {
            _game = new ChessGame();
            RefreshCellsFromState();
        }
        private void RefreshCellsFromState()
        {
            foreach (var cell in ChessBoardCells)
            {
                cell.Piece = chessBoardState.Squares[
                    cell.Row, cell.Column];
            }            

            return;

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

                        Piece = chessBoardState.Squares[row, col]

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
           

            // Первый клик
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

            var source = _selectedCell!; // гарантируем анализатору, что значение не null

            // Снимаем предыдущее выделение
            source.IsSelected = false;
            _selectedCell = null;

            // Повторный клик по той же клетке
            if (ReferenceEquals(source, cell))
            {
                HideLegalMoves();
                return;
            }


            // Дополнительная явная проверка: у исходной клетки всё ещё должна быть фигура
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
            if (source.Piece is not ChessPiece)
                return;

            var from = new Position(source.Row, source.Column);
            var to = new Position(target.Row, target.Column);

            HideLegalMoves();

            if (SessionMode == GameSessionMode.Online)
            {
                if (_connection.CurrentRoomId is not string roomId)
                    return;

                try
                {
                    bool accepted = await _connection.SendMoveAsync(
                        roomId, from, to);

                    if (!accepted)
                        Debug.WriteLine("Server rejected move");
                }
                catch (Exception ex)
                {
                    Debug.WriteLine($"Network error: {ex.Message}");
                }

                return;
            }

            // Local
            if (_game.TryMove(from, to))
            {
                UpdateAfterMove();
            }
        }

        private void CheckIfKingCheckMateAndUpdateHighlight()
        {
            // Убираем предыдущую подсветку шаха
            foreach (var cell in ChessBoardCells)
            {
                cell.IsChecked = false;
            }

            // Проверяем обоих королей
            foreach (var kingColor in new[]
            {
                    PieceColor.White,
                    PieceColor.Black
            })
            {
                var kingCell = ChessBoardCells.FirstOrDefault(c =>
                    c.Piece is { Type: PieceType.King } king &&
                    king.Color == kingColor);

                if (kingCell is null)
                    continue;


                var enemyColor = kingColor == PieceColor.White
                                            ? PieceColor.Black
                                            : PieceColor.White;


                if (chessAttackMap.IsAttacked(chessBoardState._kingPositions[kingColor], enemyColor))
                {
                    kingCell.IsChecked = true;

                    if (chessAttackMap.IsKingCheckMate(kingColor, chessBoardState))
                    {
                        MessageBox.Show("Game Over");
                    }
                }
            }
        }

        private void ShowLegalMoves(Position selectedPosition)
        {

            HideLegalMoves();
            _visibleMoves.Clear();

            var moves = chessMoveService.GetLegalMoves(
                selectedPosition,
                chessBoardState);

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
                return;                                   // локальная партия: сервер ею не управляет

            if (move.GameNumber < currentGame)
                return;                                   // опоздавшее сообщение прошлой партии

            bool expected =
                move.GameNumber == currentGame &&
                move.Ply == _game.Board.MoveHistory.Count + 1;

            if (!expected || !_game.TryMove(move.From, move.To))
            {
                await ResyncAsync();                      // расхождение: берём состояние у сервера
                return;
            }

            UpdateAfterMove();
            ApplyClockSnapshot(move.Clock);
        }


        private bool CanSelectPiece(ChessPiece piece)
        {
            if (!chessRules.MayPieceMove(piece))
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

            CheckIfKingCheckMateAndUpdateHighlight();

            HistoryPanel?.Clock?.SwitchPlayer();
        }

        public void RestoreSnapshot(GameSnapshot snapshot)
        {
            ChessGame restoredGame = new ChessGame();

            foreach (ChessMoveRecord move in snapshot.Moves)
            {
                bool accepted = move.Kind switch
                {
                    MoveKind.KingSideCastle or MoveKind.QueenSideCastle
                        => restoredGame.TryCastle(
                            move.From, move.To),

                    MoveKind.Promotion
                        => throw new NotSupportedException(
                            "Promotion replay is not implemented"),

                    _ => restoredGame.TryNormalMove(
                        move.From, move.To)
                };

                if (!accepted)
                {
                    throw new InvalidOperationException(
                        $"Cannot restore move: {move.From} -> {move.To}");
                }
            }       

            // Заменяем игру только после успешного Replay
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

        // Взять состояние партии у сервера. Вызывается, когда ход сервера
        // не сошёлся с доской, и после автоматического переподключения.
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

                // Та же партия: позицию, историю и часы доска чинит сама
                if (snapshot.GameNumber == _gameNumber)
                    RestoreSnapshot(snapshot);

                // Другая партия или партия окончена: это меняет состояние
                // сессии и окна, поэтому решает тот, кто сессией владеет
                if (snapshot.GameNumber != _gameNumber || snapshot.Result is not null)
                    SessionOutOfSync?.Invoke(snapshot);
            }
            catch (Exception ex)
            {
                // Сеть могла снова пропасть, снимок мог не воспроизвестись.
                // Доска остаётся прежней; следующая попытка — при следующем
                // ходе соперника или переподключении.
                Debug.WriteLine($"Resync failed: {ex.Message}");
            }
        }


    }
}

