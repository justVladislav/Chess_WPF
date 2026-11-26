using Chess.Core.Models;
using Learning_C_.ViewModels;

namespace Learning_C_.Tests.Support
{
    // Окна в тестах не нужны: ответы задаёт тест, показы просто записываются.
    public sealed class FakeDialogService : IDialogService
    {
        // Ответы на вопросы
        public bool ConfirmAnswer { get; set; } = true;
        public PieceColor? WhoResignsAnswer { get; set; }
        public PieceType? PromotionAnswer { get; set; } = PieceType.Queen;

        // Если задано — отвечает вместо ConfirmAnswer (например, бросает исключение)
        public Func<ConfirmRequest, Task<bool>>? OnConfirm { get; set; }

        // Что ViewModel просила показать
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

        // Тест изображает игрока, который закрыл настройки крестиком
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
