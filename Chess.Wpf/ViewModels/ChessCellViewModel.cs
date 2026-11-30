using CommunityToolkit.Mvvm.ComponentModel;
using System.Windows.Media;
using Chess.Core.Models;

namespace Chess.Wpf.ViewModels
{
    public partial class ChessCellViewModel : ObservableObject
    {
        // Square coordinates (0 to 7)
        public int Row { get; init; }
        public int Column { get; init; }

        [ObservableProperty]
        private Brush? _cellColor;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(PieceImagePath))]
        private ChessPiece? _piece;

        public string? PieceImagePath =>
            Piece is null
                ? null
                : $"/Resources/{Piece.Type}" +
                  $"{(Piece.Color == PieceColor.White ? "W" : "B")}.png";
       
        [ObservableProperty]
        private bool _isSelected;

        
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ShouldHighlight))]
        private bool _isChecked;

        [ObservableProperty]
        private bool _isLegalMove;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ShouldHighlight))]
        private bool _isCellAttacked; 
        
        public bool ShouldHighlight => IsCellAttacked || IsChecked;

    }

}