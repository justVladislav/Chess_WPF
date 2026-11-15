
namespace Chess.Core.Models
{
    
    public sealed record GameStartInfo(
        ChessRoomInfo Room,
        int GameNumber,        
        ClockSnapshot Clock);

}
