using System.Collections.ObjectModel;
using System.ComponentModel;
using Chess.Core.Models;
using Chess.Wpf.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Chess.Wpf.ViewModels;

// Строка чата в том виде, в каком её показывает панель
public sealed record ChatLine(string Time, string Author, string Text, bool IsMine);

// Чат онлайн-комнаты. История живёт только в этом окне: сервер её не хранит,
// после перезапуска клиента или входа в другую комнату она пустая.
public partial class ChatViewModel : ObservableObject
{
    private readonly ChessConnectionService _connection;
    private readonly GameSetupViewModel _setup;

    public ObservableCollection<ChatLine> Messages { get; } = new();

    public int MaxLength => ChatMessage.MaxLength;

    // Чат есть только у игрока, который сидит в онлайн-комнате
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
            Messages.Clear();               // сообщения принадлежат комнате

        if (e.PropertyName is nameof(GameSetupViewModel.RoomId)
                           or nameof(GameSetupViewModel.SelectedMode))
        {
            OnPropertyChanged(nameof(IsAvailable));
            SendCommand.NotifyCanExecuteChanged();
        }
    }

    // Своё сообщение тоже приходит от сервера: отдельно его не добавляем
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
            // Без связи сообщение остаётся в поле ввода: его можно отправить ещё раз
            _setup.StatusText = $"Chat message was not sent: {ex.Message}";
        }
        finally
        {
            IsSending = false;
        }
    }
}
