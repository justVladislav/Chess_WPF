using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace Chess.Wpf.Views.Adorners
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

            // The adorner must not intercept the mouse.
            IsHitTestVisible = false;
        }

        public void UpdatePosition(Point position)
        {
            _position = position;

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