namespace RolePlayer.Core.GameEngine.Models;

public sealed class GameBroadcastRequest {
    public string Message { get; init; } = string.Empty;
    public MessageAudience Audience { get; init; } = MessageAudience.Public;
    public string TargetPlayer { get; init; } = string.Empty;
    public GameChatChannel? SourceChannel { get; init; }
}
