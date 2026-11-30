
using System.Windows;


namespace Chess.Wpf.Views.Dialogs
{
    /// <summary>
    /// Interaction logic for ConfirmationDialogView.xaml
    /// </summary>
    public partial class ConfirmationDialogView : Window
    {
        public ConfirmationDialogView(
            string title,
            string message,
            string icon,
            string acceptText = "Accept",
            string declineText = "Decline")
        {
            InitializeComponent();

            DialogIcon.Text = icon;
            DialogTitle.Text = title;
            DialogMessage.Text = message;

            AcceptButton.Content = acceptText;
            DeclineButton.Content = declineText;
        }

        private void Accept_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
        }

        private void Decline_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
        }
    }
}
