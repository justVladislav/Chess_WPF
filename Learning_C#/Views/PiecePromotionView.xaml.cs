using Chess.Core.Models;
using System.ComponentModel;
using System.Windows;

namespace Learning_C_.Views
{
    /// <summary>
    /// Логика взаимодействия для PiecePromotionView.xaml
    /// </summary>
    public partial class PiecePromotionView : Window, INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        private readonly PieceType[] _promotionOptions =
        [
            PieceType.Queen,
            PieceType.Rook,
            PieceType.Bishop,
            PieceType.Knight
        ];

        private int _selectedIndex = 0;

        public PieceType SelectedPiece =>
            _promotionOptions[_selectedIndex];

        public string SelectedPieceName =>
            SelectedPiece.ToString();

        private string? _pieceImagePath;

        public string? PieceImagePath
        {
            get => _pieceImagePath;
            private set
            {
                _pieceImagePath = value;
                OnPropertyChanged(nameof(PieceImagePath));
            }
        }

        private char pieceColor;

        public PiecePromotionView(PieceColor color)
        {
            InitializeComponent();
            DataContext = this;

            pieceColor = color == PieceColor.Black ? 'B' : 'W';

            UpdateSelection();
        }

        private void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(
                this,
                new PropertyChangedEventArgs(propertyName));
        }

        private void UpdateSelection()
        {
            OnPropertyChanged(nameof(SelectedPieceName));
            PieceImagePath = $"/Resources/{SelectedPieceName}{pieceColor}.png";

        }

        private void Next_Click(object sender, RoutedEventArgs e)
        {
            _selectedIndex =
                (_selectedIndex + 1) % _promotionOptions.Length;

            UpdateSelection();
        }

        private void Previous_Click(object sender, RoutedEventArgs e)
        {
            _selectedIndex =
                (_selectedIndex - 1 + _promotionOptions.Length)
                % _promotionOptions.Length;

            UpdateSelection();
        }

        private void Confirm_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
        }
    }
}
