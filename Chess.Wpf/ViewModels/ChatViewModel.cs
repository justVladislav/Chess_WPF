using System.Collections.ObjectModel;
using System.ComponentModel;
using Chess.Core.Models;
using Chess.Wpf.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Chess.Wpf.ViewModels;

// A chat line as the panel shows it
public sealed record ChatLine(string Time, string Author, string Text, bool IsMine);

// Online room chat. The history lives only in this window: the server does not store it,
// so it is empty after a client restart or after entering another room.
public partial class ChatViewModel : ObservableObject
{
    private readonly ChessConnectionService _connection;
    private readonly GameSetupViewModel _setup;

    public ObservableCollection<ChatLine> Messages { get; } = new();

    public int MaxLength => ChatMessage.MaxLength;

    // Only a player seated in an online room has a chat
    public bool IsAvailable => _setup.IsOnline && _setup.RoomId is not null;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private string _draft = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SendCommand))]
    private bool _isSending;

    public ChatViewModel(ChessConnectionService connection, GameSetupViewModel setup)
    {
        _connection = connection;
        _setup = setup;

        _connection.ChatReceived += OnChatReceived;
        _setup.PropertyChanged += OnSetupChanged;
    }

    private void OnSetupChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(GameSetupViewModel.RoomId))
            Messages.Clear();               // messages belong to the room

        if (e.PropertyName is nameof(GameSetupViewModel.RoomId)
                           or nameof(GameSetupViewModel.SelectedMode))
        {
            OnPropertyChanged(nameof(IsAvailable));
            SendCommand.NotifyCanExecuteChanged();
        }
    }

    // Our own message also comes from the server: do not add it separately
    private void OnChatReceived(ChatMessage message)
    {
        if (!IsAvailable)
            return;

        bool mine = message.From == _setup.PlayerColor;

        Messages.Add(new ChatLine(
            message.SentAt.ToLocalTime().ToString("HH:mm"),
            mine ? "You" : message.From.ToString(),
            message.Text,
            mine));
    }

    private bool CanSend() =>
        IsAvailable && !IsSending && !string.IsNullOrWhiteSpace(Draft);

    [RelayCommand(CanExecute = nameof(CanSend))]
    private async Task SendAsync()
    {
        string text = Draft.Trim();

        if (_setup.RoomId is not { } roomId || text.Length == 0)
            return;

        IsSending = true;

        try
        {
            if (await _connection.SendChatMessageAsync(roomId, text))
                Draft = string.Empty;
            else
                _setup.StatusText = "Chat message was not sent";
        }
        catch (Exception ex)
        {
            // Without a connection the text stays in the input box so it can be sent again
            _setup.StatusText = $"Chat message was not sent: {ex.Message}";
        }
        finally
        {
            IsSending = false;
        }
    }
}
