using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Chess.Wpf.Views
{
    // Высота строки Grid по видимости её содержимого: видно — доля «*»
    // из параметра, скрыто — 0. Строка со «*» и скрытым содержимым
    // иначе всё равно забирала бы свою долю места.
    public sealed class VisibilityToGridLengthConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is not Visibility.Visible)
                return new GridLength(0);

            double stars = double.TryParse(parameter as string, NumberStyles.Float,
                CultureInfo.InvariantCulture, out double weight) ? weight : 1;

            return new GridLength(stars, GridUnitType.Star);
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
