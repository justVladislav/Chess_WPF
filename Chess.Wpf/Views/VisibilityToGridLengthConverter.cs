using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Chess.Wpf.Views
{
    // Grid row height from the visibility of its content: visible gives the "*" share
    // from the parameter, hidden gives 0. Otherwise a "*" row with hidden content
    // would still take its share of the space.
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
