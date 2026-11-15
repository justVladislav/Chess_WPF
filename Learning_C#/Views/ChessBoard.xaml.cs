using Learning_C_.ViewModels;
using Learning_C_.Views.Adorners;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;


namespace Learning_C_.Views
{
    /// <summary>
    /// Логика взаимодействия для ChessBoard.xaml
    /// </summary>
    public partial class ChessBoard : UserControl
    {

        private Point _dragStart;
        private ChessCellViewModel? _dragSource;
        private DraggedPieceAdorner? _dragAdorner;
        public ChessBoard()
        {
            InitializeComponent();
        }

        // 1. Mouse Down
        private void Cell_MouseDown(
            object sender,
            MouseButtonEventArgs e)
        {
            if (sender is not Button button)
                return;

            if (button.DataContext is not ChessCellViewModel cell)
                return;

            _dragStart = e.GetPosition(button);
            _dragSource = cell.Piece is not null ? cell : null;

            if (DataContext is not ChessBoardViewModel vm)
                return;

            if (vm.SelectCellForMoveCommand.CanExecute(cell))
                vm.SelectCellForMoveCommand.Execute(cell);

        }

        private void Cell_MouseUp(
                object sender,
                MouseButtonEventArgs e)
        {
            if (sender is not Button button)
                return;      

            if (DataContext is not ChessBoardViewModel vm)
                return;

            if (vm.CancelSelectCommand.CanExecute(null))
                vm.CancelSelectCommand.Execute(null);

        }

        // 2. Mouse Move
        private void Cell_MouseMove(
            object sender,
            MouseEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed)
                return;

            if (_dragSource is null)
                return;

            if (sender is not Button button)
                return;

            Point current = e.GetPosition(button);

            double dx = Math.Abs(current.X - _dragStart.X);
            double dy = Math.Abs(current.Y - _dragStart.Y);

            if (dx < SystemParameters.MinimumHorizontalDragDistance &&
                dy < SystemParameters.MinimumVerticalDragDistance)
                return;

            // Получаем Image из содержимого кнопки.
            var image = (button.Content as Grid)?
                .Children.OfType<Image>().FirstOrDefault();

            if (image?.Source is null)
                return;

            // Находим слой Adorner над доской.
            var layer = AdornerLayer.GetAdornerLayer(BoardRoot);

            if (layer is null)
                return;

            var source = _dragSource;
            _dragSource = null;

            // Размер копии фигуры.
            double size = Math.Min(
                button.ActualWidth,
                button.ActualHeight) * 0.85;

            var adorner = new DraggedPieceAdorner(
                BoardRoot,
                image.Source,
                size);

            _dragAdorner = adorner;

            // Добавляем копию поверх доски.
            layer.Add(adorner);
            adorner.UpdatePosition(current);

            // Скрываем оригинал на время переноса.
            double previousOpacity = image.Opacity;
            image.Opacity = 0;

            // Button больше не должен удерживать мышь.
            Mouse.Capture(null);

            var data = new DataObject(
                typeof(ChessCellViewModel),
                source);

            try
            {
                DragDrop.DoDragDrop(
                    button,
                    data,
                    DragDropEffects.Move);
            }
            finally
            {
                // Восстанавливаем UI даже при отмене.
                image.Opacity = previousOpacity;

                layer.Remove(adorner);
                _dragAdorner = null;
                _dragSource = null;
            }

            e.Handled = true;
        }

        // 3. DragOver — показываем допустимый Drop
        private void Cell_DragOver(
            object sender,
            DragEventArgs e)
        {
            bool hasCell = e.Data.GetDataPresent(
                typeof(ChessCellViewModel));

            e.Effects = hasCell
                ? DragDropEffects.Move
                : DragDropEffects.None;

            if (hasCell)
            {
                _dragAdorner?.UpdatePosition(
                    e.GetPosition(BoardRoot));
            }

            e.Handled = true;
        }

        // 4. Drop
        private void Cell_Drop(
            object sender,
            DragEventArgs e)
        {
            if (sender is not Button button ||
                button.DataContext is not ChessCellViewModel target)
                return;

            if (e.Data.GetData(
                    typeof(ChessCellViewModel))
                is not ChessCellViewModel source)
                return;

            if (ReferenceEquals(source, target))
            {
                if (DataContext is not ChessBoardViewModel _vm)
                    return;

                if (_vm.CancelSelectCommand.CanExecute(null))
                    _vm.CancelSelectCommand.Execute(null);

                return;
            }    
                

            if (DataContext is not ChessBoardViewModel vm)
                return;

            var request = new MoveRequest(source, target);

            if (vm.MovePieceCommand.CanExecute(request))
                vm.MovePieceCommand.Execute(request);


            e.Handled = true;
        }

    }
}
