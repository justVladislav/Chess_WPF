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

            // A new chat message must be visible right away, without scrolling by hand
            ((INotifyCollectionChanged)ChatItems.Items).CollectionChanged += (_, e) =>
            {
                // Scroll after layout: otherwise the new line is not measured yet
                if (e.Action == NotifyCollectionChangedAction.Add)
                    Dispatcher.InvokeAsync(ChatScroll.ScrollToEnd, DispatcherPriority.Background);
            };
        }
    }
}
