namespace Learning_C_.Tests.Support
{
    // Часы, которые идут только когда тест скажет Advance.
    // Нужны, чтобы проверять «гость не вернулся за 45 секунд» и падение
    // флага без ожидания. Advance двигает и дату, и метку для часов партии.
    public sealed class ManualTimeProvider : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        // ChessRoomClock меряет ход метками GetTimestamp/GetElapsedTime
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override long GetTimestamp() => _now.UtcTicks;

        public void Advance(TimeSpan by) => _now += by;
    }
}
