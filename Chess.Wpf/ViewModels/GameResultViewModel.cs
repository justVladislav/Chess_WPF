
using Chess.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;


namespace Chess.Wpf.ViewModels
{
    public partial class GameResultViewModel : ObservableObject
    {

        [ObservableProperty]
        private bool? _isDraw;

        // Window title: who won, or "Draw"
        [ObservableProperty]
        private string? _winnerTitle;

        // Line under the title: how the game ended
        [ObservableProperty]
        private string? _description;

        [ObservableProperty]
        private GameEndReason? _reason;

        public event Action? OnRevancheRequested;
        public event Action? OnNewGameRequested;
        public GameResultViewModel()
        {

        }

        // All window texts are built from a single GameResult,
        // so the window does not guess the reason from IsDraw.
        public void Apply(GameResult result)
        {
            IsDraw = result.IsDraw;
            Reason = result.Reason;

            WinnerTitle = result.Winner switch
            {
                PieceColor.White => "White Player Wins",
                PieceColor.Black => "Black Player Wins",
                _ => "Draw"
            };

            Description = DescribeReason(result);
        }

        private static string DescribeReason(GameResult result)
        {
            // The loser is needed for resignation and timeout
            string loser = result.Winner switch
            {
                PieceColor.White => "Black",
                PieceColor.Black => "White",
                _ => ""
            };

            return result.Reason switch
            {
                GameEndReason.Checkmate => "by Checkmate",
                GameEndReason.Resignation => $"{loser} Resigned",
                GameEndReason.Timeout => $"{loser} Ran Out of Time",
                GameEndReason.Stalemate => "by Stalemate",
                GameEndReason.DrawAgreement => "by Agreement",
                GameEndReason.InsufficientMaterial => "by Insufficient Material",
                GameEndReason.FiftyMoveRule => "by the 50-Move Rule",
                GameEndReason.ThreefoldRepetition => "by Threefold Repetition",
                GameEndReason.TimeoutVsInsufficientMaterial => "Time Out vs Insufficient Material",
                _ => ""
            };
        }

        [RelayCommand]
        private void Revanche()
        {
            OnRevancheRequested?.Invoke();
        }


        [RelayCommand]
        private void NewGame()
        {
            OnNewGameRequested?.Invoke();
        }

    }
}
