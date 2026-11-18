using Chess.Core.Models;
using Learning_C_.ViewModels;
using Learning_C_.Views.Dialogs;
using System.Windows;
using System.Windows.Threading;

namespace Learning_C_.Views
{
    // Единственное место, которое знает, какие окна есть и как их открыть.
    // Решений по игре здесь нет: показать окно и вернуть ответ.
    public sealed class WpfDialogService : IDialogService
    {
        private readonly Window _owner;
        private readonly CompanionWindow _settings = new();
        private readonly CompanionWindow _result = new();
        private bool _exiting;

        public WpfDialogService(Window owner)
        {
            _owner = owner;

            // Когда закрывается главное окно, дочерние закрываются сами.
            // Считать это действием игрока нельзя.
            _owner.Closing += (_, _) => _exiting = true;
        }

        // ------------------------------------------------ вопросы

        public async Task<bool> ConfirmAsync(ConfirmRequest request)
        {
            await Dispatcher.Yield();          // отпустить текущий обработчик

            var dialog = new ConfirmationDialogView(
                request.Title, request.Message, request.Icon,
                request.AcceptText, request.DeclineText)
            {
                Owner = _owner
            };

            return dialog.ShowDialog() == true;
        }

        public async Task<PieceColor?> AskWhoResignsAsync()
        {
            await Dispatcher.Yield();

            var dialog = new WhoResignsView { Owner = _owner };

            return dialog.ShowDialog() == true ? dialog.SelectedColor : null;
        }

        public async Task<PieceType?> ChoosePromotionAsync(PieceColor color)
        {
            await Dispatcher.Yield();

            var dialog = new PiecePromotionView(color) { Owner = _owner };

            return dialog.ShowDialog() == true ? dialog.SelectedPiece : null;
        }

        // ------------------------------------------------ окна-спутники

        public void ShowSettings(MainWindowViewModel settings, Action closedByUser) =>
            _settings.Show(
                _owner,
                () => new SettingsView { DataContext = settings },
                () =>
                {
                    if (!_exiting)
                        closedByUser();
                });

        public void CloseSettings() => _settings.Close();

        public void ShowGameResult(GameResultViewModel result) =>
            _result.Show(
                _owner,
                () =>
                {
                    var window = new GameResultView { DataContext = result };
                    window.Exit_Game += ExitApplication;
                    return window;
                },
                closedByUser: () => { });

        public void CloseGameResult() => _result.Close();

        public void ExitApplication()
        {
            if (!_exiting)
                _owner.Close();
        }

        // Одно модальное окно, которое ViewModel открывает и закрывает по своей
        // команде. Show — заявка: окно покажется, когда текущий обработчик
        // доработает. Если Close пришёл раньше — окна не будет.
        private sealed class CompanionWindow
        {
            private Window? _window;
            private bool _wanted;

            public void Show(Window owner, Func<Window> create, Action closedByUser)
            {
                if (_wanted)
                    return;                       // уже открыто или вот-вот откроется

                _wanted = true;

                _ = owner.Dispatcher.InvokeAsync(() =>
                {
                    if (!_wanted)
                        return;                   // успели закрыть до показа

                    Window window = create();
                    window.Owner = owner;

                    window.Closed += (_, _) =>
                    {
                        _window = null;

                        if (!_wanted)
                            return;               // закрыли через Close()

                        _wanted = false;
                        closedByUser();           // закрыл игрок
                    };

                    _window = window;
                    window.ShowDialog();
                });
            }

            public void Close()
            {
                _wanted = false;
                _window?.Close();
            }
        }
    }
}

