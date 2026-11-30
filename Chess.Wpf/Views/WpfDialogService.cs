using Chess.Core.Models;
using Chess.Wpf.ViewModels;
using Chess.Wpf.Views.Dialogs;
using System.Windows;
using System.Windows.Threading;

namespace Chess.Wpf.Views
{
    // The only place that knows which windows exist and how to open them.
    // No game decisions here: show a window and return the answer.
    public sealed class WpfDialogService : IDialogService
    {
        private readonly Window _owner;
        private readonly CompanionWindow _settings = new();
        private readonly CompanionWindow _result = new();
        private bool _exiting;

        public WpfDialogService(Window owner)
        {
            _owner = owner;

            // When the main window closes, child windows close by themselves.
            // That must not count as a player action.
            _owner.Closing += (_, _) => _exiting = true;
        }

        #region Questions

        public async Task<bool> ConfirmAsync(ConfirmRequest request)
        {
            await Dispatcher.Yield();          // let the current handler finish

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

        #endregion

        #region Companion windows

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

        #endregion

        // A single modal window the ViewModel opens and closes on its own
        // command. Show is a request: the window appears when the current handler
        // finishes. If Close comes first, there will be no window.
        private sealed class CompanionWindow
        {
            private Window? _window;
            private bool _wanted;

            public void Show(Window owner, Func<Window> create, Action closedByUser)
            {
                if (_wanted)
                    return;                       // already open or about to open

                _wanted = true;

                _ = owner.Dispatcher.InvokeAsync(() =>
                {
                    if (!_wanted)
                        return;                   // closed before it was shown

                    Window window = create();
                    window.Owner = owner;

                    window.Closed += (_, _) =>
                    {
                        _window = null;

                        if (!_wanted)
                            return;               // closed through Close()

                        _wanted = false;
                        closedByUser();           // closed by the player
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

