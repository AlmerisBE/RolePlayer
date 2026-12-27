namespace RolePlayer.Core.GameEngine.Services.Handlers;

using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using System;

public class RollHostDiceHandler : IGameActionHandler {
    public string ActionType => "RollHostDice";

    public void Execute(GameActionConfig action, GameSessionContext context, IGameActionExecutionService executionService) {
        string rawMax = action.Parameters.TryGetValue("MaxRoll", out var m) ? m : "999";
        string rawCount = action.Parameters.TryGetValue("Count", out var c) ? c : "1";

        int maxRoll = int.TryParse(executionService.FormatString(rawMax, context), out int parsedMax) ? parsedMax : 999;
        int count = int.TryParse(executionService.FormatString(rawCount, context), out int parsedCount) ? parsedCount : 1;

        int clampedMax = Math.Clamp(maxRoll, 2, 999);
        int clampedCount = Math.Clamp(count, 1, 5);

        string diceCommand = ResolveDiceCommand(action, context);

        executionService.RequestHostDiceRoll(clampedMax, clampedCount);

        for (int i = 0; i < clampedCount; i++)
            executionService.RequestBroadcast($"{diceCommand} {clampedMax}");
    }

    private static string ResolveDiceCommand(GameActionConfig action, GameSessionContext context) {
        if (action.Parameters.TryGetValue("Command", out var rawCmd) && !string.IsNullOrWhiteSpace(rawCmd)) {
            string trimmed = rawCmd.Trim();
            if (trimmed.Equals("/random", StringComparison.OrdinalIgnoreCase) || trimmed.Equals("random", StringComparison.OrdinalIgnoreCase))
                return "/random";
            if (trimmed.Equals("/dice", StringComparison.OrdinalIgnoreCase) || trimmed.Equals("dice", StringComparison.OrdinalIgnoreCase))
                return GetDiceCommandForChannel(context.BroadcastChannel) ?? "/dice";
            if (trimmed.StartsWith("/dice ", StringComparison.OrdinalIgnoreCase))
                return trimmed;
        }

        return GetDiceCommandForChannel(context.BroadcastChannel) ?? "/random";
    }

    private static string? GetDiceCommandForChannel(GameChatChannel channel) {
        return channel switch {
            GameChatChannel.Party => "/dice party",
            GameChatChannel.Alliance => "/dice alliance",
            GameChatChannel.FreeCompany => "/dice freecompany",
            _ => null
        };
    }
}