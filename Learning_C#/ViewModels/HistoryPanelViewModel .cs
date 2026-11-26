using CommunityToolkit.Mvvm.ComponentModel;
using System.Collections.ObjectModel;
using Chess.Core.Models;
using Learning_C_.Models;
using CommunityToolkit.Mvvm.Input;

namespace Learning_C_.ViewModels
{
    public partial class HistoryPanelViewModel : ObservableObject
    {
        [ObservableProperty]
        PlayerState? _whitePlayer;
        
        [ObservableProperty]
        PlayerState? _blackPlayer;

        [ObservableProperty]
        ChessClock? _clock;
        public ObservableCollection<string> WhiteMoves { get; } = new();
        public ObservableCollection<string> BlackMoves { get; } = new();
        public event Action? ResignRequested;
        public event Action? DrawRequested;

        [ObservableProperty]
        private bool isBoardFlipped;

        public HistoryPanelViewModel(){ }
        public HistoryPanelViewModel(
            int min,
            int? sec,
            bool startClock = true,
            string whiteName = "White",
            string blackName = "Black")
        {
            _whitePlayer = new PlayerState(whiteName);
            _blackPlayer = new PlayerState(blackName);

            Clock = new ChessClock(min, sec);

            if (startClock)
                Clock.Start();
        }

        public void AddMove(ChessMoveRecord record)
        {
            string notation = ChessMoveFormatter.Format(record);

            var moves = record.Color == PieceColor.White
                ? WhiteMoves
                : BlackMoves;

            moves.Add($"{moves.Count + 1}) {notation}");
        }

        public void ApplyClockSnapshot(ClockSnapshot snapshot)
        {   
            if(Clock is not null)
                Clock.ApplyServerSnapshot(snapshot);
        }

        [RelayCommand]
        private async Task ApplyResignAsync()
        {           
            ResignRequested?.Invoke();

        }

        [RelayCommand]
        private async Task ApplyDrawAsync()
        {
           
            DrawRequested?.Invoke();

        }

        public void ClearHistory()
        {

            WhiteMoves.Clear();
            BlackMoves.Clear();

        }

    }
}
