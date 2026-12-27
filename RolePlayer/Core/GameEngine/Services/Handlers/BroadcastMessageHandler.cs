namespace RolePlayer.Core.GameEngine.Services.Handlers;

using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;

public class BroadcastMessageHandler : IGameActionHandler {
    public string ActionType => "BroadcastMessage";

    public void Execute(GameActionConfig action, GameSessionContext context, IGameActionExecutionService executionService) {
        if (!action.Parameters.TryGetValue("Message", out var rawMessage) || string.IsNullOrWhiteSpace(rawMessage)) return;

        string formattedMessage = executionService.FormatString(rawMessage, context);
        MessageAudience audience = action.Parameters.TryGetValue("Audience", out var rawAudience)
            ? MessageAudienceParser.Parse(rawAudience)
            : MessageAudience.Public;

        string? targetPlayer = context.CurrentEvent?.Sender;
        GameChatChannel? sourceChannel = (context.CurrentEvent as ChatGameEvent)?.Channel;

        executionService.RequestBroadcast(formattedMessage, audience, targetPlayer, sourceChannel);
    }
}