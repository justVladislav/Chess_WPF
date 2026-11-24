using Chess.Core.Models;

namespace Learning_C_.ViewModels
{
    // Что показать в окне подтверждения. Тексты решает ViewModel, окно их только рисует.
    public sealed record ConfirmRequest(
        string Title,
        string Message,
        string Icon,
        string AcceptText,
        string DeclineText)
    {
        public static ConfirmRequest DrawOffer { get; } = new(
            "DRAW OFFER",
            "Your opponent offers a Draw.\nDo you accept?",
            "½",
            "✓ Accept Draw",
            "No, Continue");

        public static ConfirmRequest RematchOffer { get; } = new(
            "REMATCH OFFER",
            "Your opponent offers a Rematch.\nDo you accept?",
            "♞",
            "✓ Accept Rematch",
            "Decline");

        public static ConfirmRequest NewGameOffer { get; } = new(
            "NEW GAME OFFER",
            "Your opponent offers a New Game.\nDo you accept?",
            "♞",
            "✓ Accept",
            "Decline");

        // Автопереподключение исчерпало попытки (A5)
        public static ConfirmRequest ConnectionClosed { get; } = new(
            "CONNECTION LOST",
            "Connection to the server was lost.\nRejoin the room?",
            "⟳",
            "⟳ Rejoin",
            "Exit Game");

        // Связь вернулась, а комнаты на сервере уже нет
        public static ConfirmRequest RoomLost { get; } = new(
            "ROOM CLOSED",
            "The room is no longer available:\nboth players left it, or the server was restarted.",
            "♚",
            "New Game",
            "Exit Game");

    }

    // Всё, что ViewModel нужно от окон. Здесь нет ни одного типа WPF.
    public interface IDialogService
    {
        // ---- Вопросы: ViewModel ждёт ответ и продолжает с ним ----
        Task<bool> ConfirmAsync(ConfirmRequest request);       // true — согласился
        Task<PieceColor?> AskWhoResignsAsync();                // null — закрыли без выбора
        Task<PieceType?> ChoosePromotionAsync(PieceColor color);

        // ---- Окна-спутники: открылись и живут, пока ViewModel работает ----
        // closedByUser вызывается, только если окно закрыл игрок
        void ShowSettings(MainWindowViewModel settings, Action closedByUser);
        void CloseSettings();
        void ShowGameResult(GameResultViewModel result);
        void CloseGameResult();
        void ExitApplication();
    }
}
