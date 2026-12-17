namespace RolePlayer.Core.GameEngine.Services.Handlers;

using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using System.Collections.Generic;
using System.Linq;

public class BroadcastPayoutsHandler : IGameActionHandler {
    private IBetAmountParser amountParser;

    public string ActionType => "BroadcastPayouts";

    public BroadcastPayoutsHandler(IBetAmountParser amountParser) {
        this.amountParser = amountParser;
    }

    public void Execute(GameActionConfig action, GameSessionContext context, IGameActionExecutionService executionService) {
        string prefix = action.Parameters.TryGetValue("Prefix", out var pfx) && !string.IsNullOrWhiteSpace(pfx) ? pfx : "[Payouts]";
        string noWinnersMsg = action.Parameters.TryGetValue("NoWinnersMessage", out var nw) && !string.IsNullOrWhiteSpace(nw)
            ? nw
            : "[House] No winning bets this round.";

        var winningGroups = context.LastRoundPayouts
            .Where(p => p.TotalPayout > 0)
            .GroupBy(p => p.PlayerName)
            .Select(g => new {
                Player = g.Key,
                TotalReturn = g.Sum(x => x.TotalPayout),
                TotalProfit = g.Sum(x => x.NetProfit)
            })
            .OrderByDescending(g => g.TotalReturn)
            .ToList();

        if (winningGroups.Count == 0) {
            executionService.RequestBroadcast(executionService.FormatString(noWinnersMsg, context));
            return;
        }

        var segments = new List<string>(winningGroups.Count);
        foreach (var winner in winningGroups) {
            string profitSign = winner.TotalProfit >= 0 ? "+" : string.Empty;
            segments.Add($"{winner.Player}: {this.amountParser.Format(winner.TotalReturn)}g ({profitSign}{this.amountParser.Format(winner.TotalProfit)}g)");
        }

        executionService.RequestBroadcast($"{prefix} {string.Join(" | ", segments)}");
    }
}