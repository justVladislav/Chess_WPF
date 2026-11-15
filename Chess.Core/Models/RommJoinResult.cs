
namespace Chess.Core.Models
{
    public sealed record RoomJoinResult(
        PieceColor Color,
        string RejoinToken,
        bool Resumed
    );
}
