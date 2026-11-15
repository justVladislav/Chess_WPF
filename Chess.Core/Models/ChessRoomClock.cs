
namespace Chess.Core.Models
{
    public sealed record ClockSnapshot(
        long WhiteMilliseconds,
        long BlackMilliseconds,
        PieceColor ActivePlayer,
        bool IsRunning,
        DateTimeOffset Timestamp
    );
}
