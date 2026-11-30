namespace Chess.Tests.Support
{
    // A clock that moves only when the test calls Advance.
    // Used to check "the guest did not return within 45 seconds" and a falling
    // flag without waiting. Advance moves both the date and the timestamp for the game clocks.
    public sealed class ManualTimeProvider : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        // ChessRoomClock measures moves with GetTimestamp/GetElapsedTime
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _now.UtcTicks;

        public void Advance(TimeSpan by) => _now += by;
    }
}
