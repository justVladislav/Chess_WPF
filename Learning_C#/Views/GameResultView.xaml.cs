
using System.Windows;
using System.Windows.Controls;


namespace Learning_C_.Views{

    public partial class GameResultView : Window
    {

        public event Action? Exit_Game;
        public GameResultView()
        {
            InitializeComponent();
            
        }

        private void Exit_Click(object sender, RoutedEventArgs e)
        {
            Exit_Game?.Invoke();
        }



    }
}
