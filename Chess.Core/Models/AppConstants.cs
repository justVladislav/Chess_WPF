
namespace Chess.Core.AppConstants
{
    // Core/AppConstants.cs    
    public record TimeOption(
        string Title,
        GameSettings Settings
    );

    public class TimeCategory
    {
        public string Title { get; set; } = string.Empty;
        public List<TimeOption> Buttons { get; set; } = new();
    }
    public static class AppConstants 
    {

        public static readonly TimeOption NormalChess = new 
            TimeOption("Normal Chess", 
            new GameSettings(GameMode.Normal, 
            new TimeControl(60, 1)));

        public static List<TimeCategory> Categories { get; } =
        [
            new TimeCategory
        {
            Title = "🚀 Bullet",
            Buttons =
            [
                new("1 Minute",
                    new(GameMode.Bullet, new(1, 0))),

                new("1 | 1",
                    new(GameMode.Bullet, new(1, 1))),

                new("2 | 1",
                    new(GameMode.Bullet, new(2, 1)))
            ]
        },

        new TimeCategory
        {
            Title = "⚡ Blitz",
            Buttons =
            [
                new("3 Minutes",
                    new(GameMode.Blitz, new(3, 0))),

                new("3 | 2",
                    new(GameMode.Blitz, new(3, 2))),

                new("5 Minutes",
                    new(GameMode.Blitz, new(5, 0)))
            ]
        },

        new TimeCategory
        {
            Title = "⏱ Rapid",
            Buttons =
            [
                new("10 Minutes",
                    new(GameMode.Rapid, new(10, 0))),

                new("15 | 10",
                    new(GameMode.Rapid, new(15, 10))),

                new("30 Minutes",
                    new(GameMode.Rapid, new(30, 0)))
            ]
        }
        ];
    }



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
