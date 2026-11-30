using Chess.Core.Models;

namespace Chess.Wpf.ViewModels
{
    // What to show in a confirmation dialog. The ViewModel decides the texts, the window only draws them.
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

        // Auto-reconnect gave up
        public static ConfirmRequest ConnectionClosed { get; } = new(
            "CONNECTION LOST",
            "Connection to the server was lost.\nRejoin the room?",
            "⟳",
            "⟳ Rejoin",
            "Exit Game");

        // The connection is back, but the room is gone from the server
        public static ConfirmRequest RoomLost { get; } = new(
            "ROOM CLOSED",
            "The room is no longer available:\nboth players left it, or the server was restarted.",
            "♚",
            "New Game",
            "Exit Game");

    }

    // Everything the ViewModel needs from windows. No WPF types here.
    public interface IDialogService
    {
        #region Questions: the ViewModel awaits the answer and continues with it
        Task<bool> ConfirmAsync(ConfirmRequest request);       // true: accepted
        Task<PieceColor?> AskWhoResignsAsync();                // null: closed without a choice
        Task<PieceType?> ChoosePromotionAsync(PieceColor color);

        #endregion

        #region Companion windows: stay open while the ViewModel works
        // closedByUser is called only if the player closed the window
        void ShowSettings(MainWindowViewModel settings, Action closedByUser);
        void CloseSettings();
        void ShowGameResult(GameResultViewModel result);
        void CloseGameResult();
        void ExitApplication();

        #endregion
    }
}
