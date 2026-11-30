
namespace Chess.Core.Models
{
    public interface IChessClient
    {
        Task RoomUpdated(ChessRoomInfo info);
        Task GameStarted(GameStartInfo start);
        Task MoveApplied(AppliedMove move);
        Task GameFinished(GameResult result);
        Task NewGameOffered();
        Task NewGameAccepted();
        Task NewGameDeclined();
        Task DrawOffered();
        Task DrawDeclined();
        Task RematchOffered();
        Task RematchDeclined();
        Task ChatReceived(ChatMessage message);
    }


}
