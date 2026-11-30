using Chess.Wpf.Views;

namespace Chess.Tests
{
    // In the last 10 seconds the clock shows tenths
    public class ClockTimeConverterTests
    {
        [Theory]
        [InlineData(65 * 60_000, "1:05:00")]
        [InlineData(3 * 60_000, "3:00")]
        [InlineData(10_000, "0:10")]
        [InlineData(9_450, "0:09.4")]
        [InlineData(0, "0:00.0")]
        [InlineData(-300, "0:00.0")]      // the flag fell between ticks
        public void Format_ShowsTenthsOnlyAtTheEnd(int milliseconds, string expected) =>
            Assert.Equal(expected, ClockTimeConverter.Format(TimeSpan.FromMilliseconds(milliseconds)));
    }
}
