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

        // Партия окончена: ходить больше нельзя, пока не начнётся следующая
        private bool _isFinished;

        // Связь с сервером прервана: ходы не дойдут, доска ждёт переподключения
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

        // Что сказать игроку о его ходе: отклонён сервером, не дошёл (D4)
        public event Action<string>? StatusChanged;
        private int? _gameNumber;

        // Номер партии, которую показывает доска. null — локальная партия.
        public int? GameNumber => _gameNumber;

        // Сервер сообщил состояние, которое доска не может применить сама:
        // идёт другая партия или партия уже окончена. Решает владелец сессии.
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

            Reset_Game();

            _isFinished = false;
            IsOffline = false;
            _gameNumber = currentGameNumber;
            SessionMode = mode;

            // Часы прошлой партии больше не должны ни тикать, ни завершать партию
            if (HistoryPanel?.Clock is { } oldClock)
            {
                oldClock.TimeExpired -= OnLocalTimeExpired;
                oldClock.Stop();
            }

            // Локально за доской двое — «White» и «Black».
            // Онлайн важно, кто из двух я: «You» и «Opponent» (D2).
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

            // Локально время считает клиент: флаг упал — партия окончена.
            // Онлайн результат по времени присылает сервер (ClockWatcher).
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

        public void Finish_Game()
        {
            _isFinished = true;
            HistoryPanel?.Clock?.Stop();

            // Выбранная фигура и подсветка ходов после конца партии не нужны
            ClearSelection();
        }

        public void Reset_Game()
        {
            _game = new ChessGame();
            RefreshCellsFromState();

            // Выделение, подсветка ходов и шаха прошлой партии
            ClearSelection();
            UpdateCheckHighlight();
        }

        private void OnLocalTimeExpired(PieceColor loser)
        {
            if (_isFinished || SessionMode != GameSessionMode.Local)
                return;

            // Нечем поставить мат — ничья, а не победа (B2)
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
                    return;                                              // окно закрыли — хода нет

                // Пока окно было открыто, мир мог измениться: партия кончилась
                // (время, сдача), началась новая или доску пересобрали из снимка.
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
                    // Доска не меняется до MoveApplied: отклонённый ход ничего не испортит
                    if (!await _connection.SendMoveAsync(roomId, from, to, promotion))
                        StatusChanged?.Invoke("Move rejected by server");
                }
                catch (Exception ex)
                {
                    ClientLog.Error(ex, "Send move");
                    StatusChanged?.Invoke($"Move not sent: {ex.Message}");

                    // Пока ход не дошёл, могли потеряться и сообщения сервера
                    await ResyncAsync();
                }

                return;
            }

            // Local. Флаг мог упасть между тиками таймера (или пока было
            // открыто окно превращения) — такой ход уже не считается.
            if (HistoryPanel?.Clock?.CheckExpired() == true)
                return;

            if (_game.TryMove(from, to, promotion))
            {   
                UpdateAfterMove();                

                // Те же правила, что на сервере: мат, пат и ничьи по правилам
                if (_game.GetResult() is { } result)
                    GameEnded?.Invoke(result);

            }
        }

        private void UpdateCheckHighlight()
        {
            // Убираем предыдущую подсветку шаха
            foreach (var cell in ChessBoardCells)
            {
                cell.IsChecked = false;
            }

            // Есть ли шах, решает ядро; доска только подсвечивает короля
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
                return;                                   // локальная партия: сервер ею не управляет

            if (move.GameNumber < currentGame)
                return;                                   // опоздавшее сообщение прошлой партии

            bool expected =
                move.GameNumber == currentGame &&
                move.Ply == _game.Board.MoveHistory.Count + 1;

            if (!expected || !_game.TryMove(move.From, move.To, move.Promotion))
            {
                await ResyncAsync();                      // расхождение: берём состояние у сервера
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
                // Тот же вход, что у живого хода: TryMove сам узнаёт рокировку,
                // PromotedTo равен null у всех ходов, кроме превращения
                if (!restoredGame.TryMove(move.From, move.To, move.PromotedTo))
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

