
using Chess.Core.AppConstants;
using Chess.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel; 
using CommunityToolkit.Mvvm.Input;
using Learning_C_.Services;
using System.Data.Common;
using System.Drawing.Printing;
using System.Reflection.Metadata;


namespace Learning_C_.ViewModels
{

    public partial class MainWindowViewModel : ObservableObject
    {

        public GameSetupViewModel Setup { get; }
        public ChessBoardViewModel Board { get; }

        [ObservableProperty]
        private GameResultViewModel _GameResult;
        public event Action? GameFinished;
        public event Action? ShowDrawOfferView;
        public event Action? ResignRequestedLocal;
        public event Action? ShowSettingsView;    
        public event Action? CloseGameResultRequested;

        [ObservableProperty]
        private GameSessionState? _actualSessionState;
        private ChessConnectionService _connection;

        [ObservableProperty]
        private GameSettings? _currentGameSettings;

        public MainWindowViewModel(ChessConnectionService connection)
        {
            Setup = new GameSetupViewModel(connection);
            Board = new ChessBoardViewModel(connection);

            GameResult = new GameResultViewModel();
            _connection = connection;

            Board.ResignRequested += async ()
                => await OnResignRequested(); 
            Board.DrawRequested += async()
                => await OnDrawRequested();
            GameResult.OnRevancheRequested += async ()
                => await ApplyRevancheRequest();
            GameResult.OnNewGameRequested += async ()
                => await ApplyNewGameRequest();
            Board.GameEnded += ApplyGameResult;
        }



        [RelayCommand]
        private async Task ApplySettingsAsync(GameSettings? settings)
        {
            if (settings is null)
                return;

            CurrentGameSettings = settings;

            var tc = settings.TimeControl;

            if (Setup.SelectedMode == GameSessionMode.Local)
            {
                Setup.StartLocal(tc);
                return;
            }

            if (Setup.SelectedMode == GameSessionMode.Online)
            {
                await Setup.ConfigureTimeAsync(settings);
            }
        }

        public async Task CloseGameResultView()
        {
            CloseGameResultRequested?.Invoke();
        }

        public async Task OnResignRequested()
        {

            if (Setup.SelectedMode == GameSessionMode.Local)
            {
                ResignRequestedLocal?.Invoke();
            }
            if (Setup.SelectedMode == GameSessionMode.Online)
            {   

                try
                {
                    var roomId = Setup.RoomId;

                    if (string.IsNullOrWhiteSpace(roomId))
                        return ;

                    bool accepted = await _connection.TryResignAsync(roomId);

                    if (!accepted)
                        Setup.StatusText = "Server rejected requested Resign";

                    return;
                }
                catch (Exception ex)
                {
                    Setup.StatusText = $"Configuration error: {ex.Message}";
                    return;
                }

            }
        }

        public async Task OnDrawRequested()
        {
            if (Setup.SelectedMode == GameSessionMode.Local)
            {               
                ShowDrawOfferView?.Invoke();

            }
            if (Setup.SelectedMode == GameSessionMode.Online)
            {
                try
                {
                    var roomId = Setup.RoomId;

                    if (string.IsNullOrWhiteSpace(roomId))
                        return;

                    bool accepted = await _connection.TryDrawAsync(roomId);

                    if (!accepted)
                        Setup.StatusText = "Server rejected requested Draw Offer";

                    return;
                }
                catch (Exception ex)
                {
                    Setup.StatusText = $"Configuration error: {ex.Message}";
                    return;
                }
            }
        }

        public void ApplyGameResult(GameResult? result)
        {
            if (result is null ||
                ActualSessionState != GameSessionState.Playing)
                return;         

            GameResult.IsDraw = result?.IsDraw;

            if(GameResult.IsDraw != true)
                GameResult.WinnerTitle =
                    result?.Winner == PieceColor.White
                                    ? "White Player Wins"
                                    : "Black Player Wins";


            ActualSessionState = GameSessionState.Finished;

            Board.Finish_Game();
            GameFinished?.Invoke();
        }

        private async Task ApplyRevancheRequest()
        {
            if (Setup.SelectedMode == GameSessionMode.Local)
            {
                var tc = CurrentGameSettings?.TimeControl;
                if (tc is null) return;

                Setup.StartLocal(tc);
                return;
            }
            else if (Setup.SelectedMode == GameSessionMode.Online)
            {
                try
                {

                    var roomId = Setup.RoomId;

                    if (string.IsNullOrWhiteSpace(roomId))
                        return;

                    bool accepted =
                        await _connection.TryOfferRematchAsync(roomId);

                    if (!accepted)
                        Setup.StatusText = "Server rejected offered rematch";
                }
                catch (Exception ex)
                {
                    Setup.StatusText = $"Start error: {ex.Message}";
                }
            }
        }
        private async Task ApplyNewGameRequest()
        {
            if (Setup.SelectedMode == GameSessionMode.Local)
            {
                ShowSettingsView?.Invoke();
            }
        }

        public async Task ApplyDrawAsync()
        {
            try
            {
                var roomId = Setup.RoomId;

                if (string.IsNullOrWhiteSpace(roomId))
                    return;

                bool accepted = await _connection.TryApplyDrawOnline(roomId);

                if (!accepted)
                    Setup.StatusText = "Server rejected accepted Draw Offer";
            }
            catch (Exception ex)
            {
                Setup.StatusText = $"Draw Acception Failed: {ex.Message}";
            }
        }

        public async Task DeclineDrawAsync()
        {
            if (Board.SessionMode != GameSessionMode.Online)
                return;

            try
            {
                var roomId = Setup.RoomId;

                if (string.IsNullOrWhiteSpace(roomId))
                    return;

                bool declined = await _connection.TryDeclineDrawOnline(roomId);

                if (!declined)
                    Setup.StatusText = "Server rejected Draw Decline";
            }
            catch (Exception ex)
            {
                Setup.StatusText = $"Draw decline failed: {ex.Message}";
            }
        }
        public async Task ApplyRematchAsync()
        {
            try
            {
                var roomId = Setup.RoomId;

                if (string.IsNullOrWhiteSpace(roomId))
                    return;

                bool accepted = await _connection.TryAcceptRematchAsync(roomId);

                if (!accepted)
                    Setup.StatusText = "Server rejected an offered Rematch";
 

            }
            catch (Exception ex)
            {
                Setup.StatusText = $"Server Failed: {ex.Message}";
            }
        }

        public async Task DeclineRematchAsync()
        {
            if (Board.SessionMode != GameSessionMode.Online)
                return;

            try
            {
                var roomId = Setup.RoomId;

                if (string.IsNullOrWhiteSpace(roomId))
                    return;

                bool declined = await _connection.TryDeclineRematchAsync(roomId);

                if (!declined)
                    Setup.StatusText = "Server rejected Draw Decline";
            }
            catch (Exception ex)
            {
                Setup.StatusText = $"Draw decline failed: {ex.Message}";
            }
        }


    }
}

