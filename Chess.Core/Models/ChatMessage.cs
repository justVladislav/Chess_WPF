namespace Chess.Core.Models
{
    // A room chat message. The server does not store it: it only validates and forwards it.
    // The author is the player's color: rooms have no other names.
    public sealed record ChatMessage(PieceColor From, string Text, DateTimeOffset SentAt)
    {
        public const int MaxLength = 300;
    }
}
