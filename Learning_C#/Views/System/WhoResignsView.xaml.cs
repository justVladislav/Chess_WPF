using Chess.Core.Models;

using System.Windows;


namespace Learning_C_.Views.Dialogs
{
    /// <summary>
    /// Логика взаимодействия для WhoResignsView.xaml
    /// </summary>
    public partial class WhoResignsView : Window
    {
        public PieceColor? SelectedColor { get; private set; }

        public WhoResignsView()
        {
            InitializeComponent();
        }

        private void White_Click(object sender, RoutedEventArgs e)
        {
            SelectedColor = PieceColor.White;
            DialogResult = true;
        }

        private void Black_Click(object sender, RoutedEventArgs e)
        {
            SelectedColor = PieceColor.Black;
            DialogResult = true;
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}
