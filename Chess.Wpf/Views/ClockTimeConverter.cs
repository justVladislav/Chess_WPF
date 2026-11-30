using System.Globalization;
using System.Windows.Data;

namespace Chess.Wpf.Views
{
    // Clock text. Tenths of a second matter at the end of a game:
    //   1:05:00  an hour or more
    //   3:00     minutes
    //   0:09.4   the last 10 seconds
    public sealed class ClockTimeConverter : IValueConverter
    {
        private static readonly TimeSpan TenthsBelow = TimeSpan.FromSeconds(10);

        public static string Format(TimeSpan time)
        {
            if (time < TimeSpan.Zero)
                time = TimeSpan.Zero;

            if (time < TenthsBelow)
                return $"0:{time.Seconds:00}.{time.Milliseconds / 100}";

            if (time.TotalHours >= 1)
                return $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}";

            return $"{(int)time.TotalMinutes}:{time.Seconds:00}";
        }

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
            value is TimeSpan time ? Format(time) : string.Empty;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
            throw new NotSupportedException();
    }
}
