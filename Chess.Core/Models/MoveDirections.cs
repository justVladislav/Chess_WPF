
namespace Chess.Core.Models
{
    public static class MoveDirections
    {

        public static (int dr, int dc)[] rookDirections =
        {
                (-1, 0),  // up
                ( 1, 0),  // down
                ( 0,-1),  // left
                ( 0, 1)   // right
            };

        public static (int dr, int dc)[] bishopDirections =
        {
                (-1,-1),
                (-1, 1),
                ( 1,-1),
                ( 1, 1)
        };

        public static  (int dr, int dc)[] knightDirections =
        {
                ( 2,-1 ),
                ( 1, -2),
                ( -1,-2),
                (-2, -1),
                ( 2, 1 ),
                ( 1, 2 ),
                ( -1, 2),
                (-2,  1)
        };       
    }
}
