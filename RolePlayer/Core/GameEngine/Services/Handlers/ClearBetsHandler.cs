namespace RolePlayer.Core.GameEngine.Services.Handlers;

using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using System;

public class ClearBetsHandler : IGameActionHandler {
    public string ActionType => "ClearBets";

    public void Execute(GameActionConfig action, GameSessionContext context, IGameActionExecutionService executionService) {
        string scope = action.Parameters.TryGetValue("Scope", out var s) ? s : "All";
        bool clearPayouts = action.Parameters.TryGetValue("ClearLastPayouts", out var cp) &&
                            bool.TryParse(cp, out bool parsedClear) &&
                            parsedClear;

        bool changed = false;

        if (scope.Equals("CurrentSender", StringComparison.OrdinalIgnoreCase)) {
            string sender = context.CurrentEvent?.Sender ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(sender))
                changed = context.ActiveBets.RemoveAll(b => b.PlayerName.Equals(sender, StringComparison.OrdinalIgnoreCase)) > 0;
        }
        else if (context.ActiveBets.Count > 0) {
            context.ActiveBets.Clear();
            changed = true;
        }

        if (clearPayouts && context.LastRoundPayouts.Count > 0) {
            context.LastRoundPayouts.Clear();
            changed = true;
        }

        if (changed) executionService.RequestBetsChange();
    }
}