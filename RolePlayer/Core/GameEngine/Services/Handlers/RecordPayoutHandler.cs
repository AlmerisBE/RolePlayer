namespace RolePlayer.Core.GameEngine.Services.Handlers;

using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using System;
using System.Globalization;

public class RecordPayoutHandler : IGameActionHandler {
    private readonly IBetAmountParser amountParser;

    public string ActionType => "RecordPayout";

    public RecordPayoutHandler(IBetAmountParser amountParser) {
        this.amountParser = amountParser;
    }

    public void Execute(GameActionConfig action, GameSessionContext context, IGameActionExecutionService executionService) {
        string rawPlayer = action.Parameters.TryGetValue("Player", out var p) && !string.IsNullOrWhiteSpace(p)
            ? p
            : "{Event.Sender}";
        string playerName = executionService.FormatString(rawPlayer, context).Trim();
        if (string.IsNullOrWhiteSpace(playerName)) return;

        long playerBetSum = 0L;
        for (int i = 0; i < context.ActiveBets.Count; i++) {
            if (context.ActiveBets[i].PlayerName.Equals(playerName, StringComparison.OrdinalIgnoreCase))
                playerBetSum += context.ActiveBets[i].Amount;
        }

        long stakeAmount = this.ResolveAmount(action, "StakeAmount", playerBetSum, context, executionService, playerBetSum);
        long totalPayout = this.ResolveAmount(action, "TotalPayout", 0L, context, executionService, playerBetSum);
        long bankCommission = this.ResolveAmount(action, "BankCommissionDelta", 0L, context, executionService, playerBetSum);

        string outcomeLabel = action.Parameters.TryGetValue("OutcomeLabel", out var ol) && !string.IsNullOrWhiteSpace(ol)
            ? this.FormatWithBetToken(ol, context, executionService, playerBetSum)
            : (totalPayout > stakeAmount ? "Win" : (totalPayout == stakeAmount ? "Push" : "Loss"));

        string betDescription = action.Parameters.TryGetValue("BetDescription", out var bd) && !string.IsNullOrWhiteSpace(bd)
            ? this.FormatWithBetToken(bd, context, executionService, playerBetSum)
            : outcomeLabel;

        bool clearPrevious = !action.Parameters.TryGetValue("ClearPrevious", out var cp) ||
                             !bool.TryParse(cp, out bool parsedClear) ||
                             parsedClear;

        var record = new PayoutRecord {
            PlayerName = playerName,
            BetDescription = betDescription,
            StakeAmount = stakeAmount,
            TotalPayout = totalPayout,
            OutcomeLabel = outcomeLabel
        };

        if (clearPrevious) context.LastRoundPayouts.Clear();
        context.LastRoundPayouts.Add(record);

        executionService.RequestBetsChange();
        executionService.RequestPayoutsRecorded(new[] { record }, bankCommission);
    }

    private long ResolveAmount(
        GameActionConfig action,
        string key,
        long fallback,
        GameSessionContext context,
        IGameActionExecutionService executionService,
        long playerBetSum) {

        if (!action.Parameters.TryGetValue(key, out var raw) || string.IsNullOrWhiteSpace(raw)) return fallback;

        string formatted = this.FormatWithBetToken(raw, context, executionService, playerBetSum).Trim();
        if (string.IsNullOrEmpty(formatted)) return fallback;

        if (long.TryParse(formatted, NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsedLong))
            return parsedLong;

        return this.amountParser.TryParse(formatted, out long parsedAmount) ? parsedAmount : fallback;
    }

    private string FormatWithBetToken(
        string template,
        GameSessionContext context,
        IGameActionExecutionService executionService,
        long playerBetSum) {

        string withBet = template.Replace("{Bet.Amount}", playerBetSum.ToString(CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase);
        return executionService.FormatString(withBet, context);
    }
}
