using System.Globalization;
using System.Windows.Data;

namespace Learning_C_.Views
{
    // Время на часах (D6). В конце партии важны десятые секунды:
    //   1:05:00  — час и больше
    //   3:00     — минуты
    //   0:09.4   — последние 10 секунд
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
