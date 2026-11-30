using Chess.Core.Models;
using Chess.Wpf.ViewModels;

namespace Chess.Tests.Support
{
    // Tests need no windows: the test sets the answers, shown windows are just recorded.
    public sealed class FakeDialogService : IDialogService
    {
        // Answers to questions
        public bool ConfirmAnswer { get; set; } = true;
        public PieceColor? WhoResignsAnswer { get; set; }
        public PieceType? PromotionAnswer { get; set; } = PieceType.Queen;

        // If set, answers instead of ConfirmAnswer (for example, throws)
        public Func<ConfirmRequest, Task<bool>>? OnConfirm { get; set; }

        // What the ViewModel asked to show
        public List<ConfirmRequest> Confirms { get; } = new();
        public GameResultViewModel? ShownResult { get; private set; }
        public bool SettingsOpen { get; private set; }
        public bool Exited { get; private set; }

        private Action? _settingsClosedByUser;

        public Task<bool> ConfirmAsync(ConfirmRequest request)
        {
            Confirms.Add(request);
            return OnConfirm?.Invoke(request) ?? Task.FromResult(ConfirmAnswer);
        }

        public Task<PieceColor?> AskWhoResignsAsync() =>
            Task.FromResult(WhoResignsAnswer);

        public Task<PieceType?> ChoosePromotionAsync(PieceColor color) =>
            Task.FromResult(PromotionAnswer);

        public void ShowSettings(MainWindowViewModel settings, Action closedByUser)
        {
            SettingsOpen = true;
            _settingsClosedByUser = closedByUser;
        }

        public void CloseSettings() => SettingsOpen = false;

        // The test plays a player who closed the settings with the X button
        public void UserClosesSettings()
        {
            SettingsOpen = false;
            _settingsClosedByUser?.Invoke();
        }

        public void ShowGameResult(GameResultViewModel result) => ShownResult = result;
        public void CloseGameResult() => ShownResult = null;
        public void ExitApplication() => Exited = true;
    }



}
