namespace Learning_C_.Tests.Support
{
    // Часы, которые идут только когда тест скажет Advance.
    // Нужны, чтобы проверять «гость не вернулся за 45 секунд» без ожидания.
    public sealed class ManualTimeProvider : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }
}
