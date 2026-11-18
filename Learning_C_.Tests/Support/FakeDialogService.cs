using Chess.Core.Models;
using Learning_C_.ViewModels;

namespace Learning_C_.Tests.Support
{
    // Окна в тестах не нужны: ответы задаёт тест, показы просто записываются.
    public sealed class FakeDialogService : IDialogService
    {
        public bool ConfirmAnswer { get; set; }
        public PieceColor? WhoResignsAnswer { get; set; }
        public PieceType? PromotionAnswer { get; set; } = PieceType.Queen;

        public List<string> Calls { get; } = new();

        public Task<bool> ConfirmAsync(ConfirmRequest request)
        {
            Calls.Add($"Confirm:{request.Title}");
            return Task.FromResult(ConfirmAnswer);
        }

        public Task<PieceColor?> AskWhoResignsAsync()
        {
            Calls.Add("AskWhoResigns");
            return Task.FromResult(WhoResignsAnswer);
        }

        public Task<PieceType?> ChoosePromotionAsync(PieceColor color)
        {
            Calls.Add($"ChoosePromotion:{color}");
            return Task.FromResult(PromotionAnswer);
        }

        public void ShowSettings(MainWindowViewModel settings, Action closedByUser) =>
            Calls.Add("ShowSettings");

        public void CloseSettings() => Calls.Add("CloseSettings");

        public void ShowGameResult(GameResultViewModel result) =>
            Calls.Add("ShowGameResult");

        public void CloseGameResult() => Calls.Add("CloseGameResult");

        public void ExitApplication() => Calls.Add("ExitApplication");
    }
}
