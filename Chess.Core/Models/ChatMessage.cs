namespace Chess.Core.Models
{
    // Сообщение чата комнаты. Сервер его не хранит: только проверяет и пересылает.
    // Автор — цвет игрока: других имён в комнате нет.
    public sealed record ChatMessage(PieceColor From, string Text, DateTimeOffset SentAt)
    {
        public const int MaxLength = 300;
    }
}
