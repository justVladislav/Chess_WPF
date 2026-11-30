

namespace Chess.Wpf.ViewModels
{
    public record MoveRequest(
        ChessCellViewModel Source,
        ChessCellViewModel Target);
}
