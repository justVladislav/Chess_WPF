
namespace Chess.Core.Models
{
    public static class MoveDirections
    {

        public static (int dr, int dc)[] rookDirections =
        {
                (-1, 0),  // Вверх
                ( 1, 0),  // Вниз
                ( 0,-1),  // Влево
                ( 0, 1)   // Вправо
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
