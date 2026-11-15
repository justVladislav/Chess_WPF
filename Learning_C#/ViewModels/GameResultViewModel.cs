
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;


namespace Learning_C_.ViewModels
{
    public partial class GameResultViewModel : ObservableObject
    {

        [ObservableProperty]
        private bool? _isDraw;

        [ObservableProperty]
        private string? _winnerTitle;       
        public event Action? OnRevancheRequested;   
        public event Action? OnNewGameRequested;   
        public GameResultViewModel()
        {           
            
        }

        [RelayCommand]
        private async Task RevancheAsync()
        {
            OnRevancheRequested?.Invoke();

        }


        [RelayCommand]
        private async Task NewGameAsync()
        {
            OnNewGameRequested?.Invoke();

        }

    }
}
