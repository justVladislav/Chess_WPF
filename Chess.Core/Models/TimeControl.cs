namespace Chess.Core.Models
{
    // Game time control: chosen by the host, drives the clocks
    public enum GameMode
    {
        Bullet,
        Blitz,
        Rapid,
        Normal
    }

    public class TimeControl
    {
        public int Minutes { get; set; }
        public int ? IncrementSeconds { get; set; }

        // Parameterless constructor for the deserializer
        public TimeControl() { }

        public TimeControl(int minutes, int ? incrementSeconds)
        {
            Minutes = minutes;
            IncrementSeconds = incrementSeconds;
        }
    }

    public record GameSettings(GameMode Mode, TimeControl TimeControl);
}
