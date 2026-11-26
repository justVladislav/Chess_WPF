namespace Chess.Core.Models
{
    // Контроль времени партии: его выбирает хост, по нему идут часы
    public enum GameMode
    {
        Bullet,
        Blitz,
        Rapid,
        Normal
    }

    // int? позволяет передавать null, а = null задает значение по умолчанию
    public class TimeControl // или record
    {
        public int Minutes { get; set; }
        public int ? IncrementSeconds { get; set; }

        // Нужен конструктор без параметров для десериализатора (если это class)
        public TimeControl() { }

        public TimeControl(int minutes, int ? incrementSeconds)
        {
            Minutes = minutes;
            IncrementSeconds = incrementSeconds;
        }
    }

    public record GameSettings(GameMode Mode, TimeControl TimeControl);
}
