using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace Learning_C_.Views.Adorners
{
    public sealed class DraggedPieceAdorner : Adorner
    {
        private readonly ImageSource _image;
        private readonly double _size;
        private Point _position;

        public DraggedPieceAdorner(
            UIElement adornedElement,
            ImageSource image,
            double size) : base(adornedElement)
        {
            _image = image;
            _size = size;

            // Adorner не должен перехватывать мышь.
            IsHitTestVisible = false;
        }

        public void UpdatePosition(Point position)
        {
            _position = position;

            // Просим WPF перерисовать Adorner.
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            base.OnRender(drawingContext);

            var rect = new Rect(
                _position.X - _size / 2,
                _position.Y - _size / 2,
                _size,
                _size);

            drawingContext.PushOpacity(0.85);
            drawingContext.DrawImage(_image, rect);
            drawingContext.Pop();
        }
    }
}