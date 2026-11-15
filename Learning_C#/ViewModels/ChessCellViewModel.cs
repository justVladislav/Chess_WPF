using CommunityToolkit.Mvvm.ComponentModel; // Если используете CommunityToolkit
using System.Windows.Media;
using Chess.Core.Models;

namespace Learning_C_.ViewModels
{
    public partial class ChessCellViewModel : ObservableObject
    {
        // Координаты клетки (от 0 до 7)
        public int Row { get; init; }
        public int Column { get; init; }

        // Цвет клетки (белый/черный или светлый/темный)
        [ObservableProperty]
        private Brush? _cellColor;

        // Символ шахматной фигуры (например, "♔", "♟" или строка/null, если клетка пуста)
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