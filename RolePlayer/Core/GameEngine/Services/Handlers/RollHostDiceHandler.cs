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

        for (int i = 0; i < clampedCount; i++)
            executionService.RequestBroadcast($"/random {clampedMax}");
    }
}