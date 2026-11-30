using System.Collections.Specialized;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Chess.Wpf.Views
{
    public partial class HistoryAndPlayersPanel : UserControl
    {
        public HistoryAndPlayersPanel()
        {
            InitializeComponent();

            // Новое сообщение чата должно быть видно сразу, без прокрутки руками
            ((INotifyCollectionChanged)ChatItems.Items).CollectionChanged += (_, e) =>
            {
                // Прокручиваем после разметки: иначе новая строка ещё не измерена
                if (e.Action == NotifyCollectionChangedAction.Add)
                    Dispatcher.InvokeAsync(ChatScroll.ScrollToEnd, DispatcherPriority.Background);
            };
        }
    }
}
