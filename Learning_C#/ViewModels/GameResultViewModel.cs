
using Chess.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;


namespace Learning_C_.ViewModels
{
    public partial class GameResultViewModel : ObservableObject
    {

        [ObservableProperty]
        private bool? _isDraw;

        // Заголовок окна: кто победил или «Draw»
        [ObservableProperty]
        private string? _winnerTitle;

        // Строка под заголовком: как закончилась партия
        [ObservableProperty]
        private string? _description;

        [ObservableProperty]
        private GameEndReason? _reason;

        public event Action? OnRevancheRequested;
        public event Action? OnNewGameRequested;
        public GameResultViewModel()
        {

        }

        // Все тексты окна строятся из одного GameResult,
        // чтобы окно не угадывало причину по IsDraw.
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
            // Проигравший нужен для сдачи и времени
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
