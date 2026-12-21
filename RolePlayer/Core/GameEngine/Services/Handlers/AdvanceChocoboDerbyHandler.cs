namespace RolePlayer.Core.GameEngine.Services.Handlers;

using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using System;
using System.Collections.Generic;
using System.Globalization;

public class AdvanceChocoboDerbyHandler : IGameActionHandler {
    private IBetAmountParser amountParser;

    public string ActionType => "AdvanceChocoboDerby";

    public AdvanceChocoboDerbyHandler(IBetAmountParser amountParser) {
        this.amountParser = amountParser;
    }

    public void Execute(GameActionConfig action, GameSessionContext context, IGameActionExecutionService executionService) {
        if (!context.Variables.TryGetValue("__derby_positions", out var posObj) || posObj is not Dictionary<int, int> positions ||
            !context.Variables.TryGetValue("__derby_names", out var namesObj) || namesObj is not Dictionary<int, string> names) { return; }

        int laneCount = positions.Count;
        if (laneCount == 0) return;

        int trackLength = this.GetIntParam(action, "TrackLength", 10, context, executionService, 4, 25);
        int stepSize = this.GetIntParam(action, "StepSize", 1, context, executionService, 1, 10);

        int targetLane = this.ResolveTargetLane(action, context, executionService, laneCount);
        if (targetLane < 1 || targetLane > laneCount) return;

        positions.TryGetValue(targetLane, out int currentPos);
        int nextPos = Math.Min(trackLength, currentPos + stepSize);
        positions[targetLane] = nextPos;

        string racerName = names.TryGetValue(targetLane, out var n) ? n : $"Racer #{targetLane}";
        string bar = BuildTrackBar(nextPos, trackLength);

        string prefix = action.Parameters.TryGetValue("ResultPrefix", out var pfx) && !string.IsNullOrWhiteSpace(pfx)
            ? pfx.Trim()
            : "[Chocobo Derby]";

        if (nextPos < trackLength) {
            executionService.RequestBroadcast($"{prefix} #{targetLane} {racerName} advances: {bar} ({nextPos}/{trackLength})");
            return;
        }

        context.Variables["derby_winner_lane"] = targetLane;
        context.Variables["derby_winner_name"] = racerName;
        context.Variables["derby_has_winner"] = true;
        context.Variables["derby_auto_running"] = false;

        long totalPool = context.TotalPoolAmount;
        string laneKey = targetLane.ToString(CultureInfo.InvariantCulture);

        long winningStake = 0L;
        for (int i = 0; i < context.ActiveBets.Count; i++) {
            if (IsBetOnLane(context.ActiveBets[i].TargetOption, laneKey, racerName)) winningStake += context.ActiveBets[i].Amount;
        }

        context.LastRoundPayouts.Clear();
        var payoutParts = new List<string>();

        foreach (var bet in context.ActiveBets) {
            bool won = IsBetOnLane(bet.TargetOption, laneKey, racerName);
            long payout = 0L;

            if (won && winningStake > 0) {
                double share = (double)bet.Amount / winningStake;
                payout = (long)Math.Floor(totalPool * share);
            }

            context.LastRoundPayouts.Add(new PayoutRecord {
                PlayerName = bet.PlayerName,
                BetDescription = $"#{targetLane} {racerName} ({this.amountParser.Format(bet.Amount)}g)",
                StakeAmount = bet.Amount,
                TotalPayout = payout,
                OutcomeLabel = won ? "Winner" : "Loss"
            });

            if (won && payout > 0) payoutParts.Add($"{bet.PlayerName}: {this.amountParser.Format(payout)}g");
        }

        context.ActiveBets.Clear();
        executionService.RequestBetsChange();

        string payoutText = payoutParts.Count > 0
            ? $"Payouts ({this.amountParser.Format(totalPool)}g pool): {string.Join(" | ", payoutParts)}"
            : $"No winning bets on #{targetLane} ({this.amountParser.Format(totalPool)}g pool).";

        executionService.RequestBroadcast($"{prefix} #{targetLane} {racerName} crosses the finish line! {payoutText}");
    }

    private int ResolveTargetLane(
        GameActionConfig action,
        GameSessionContext context,
        IGameActionExecutionService executionService,
        int laneCount) {

        if (action.Parameters.TryGetValue("LaneSource", out var rawSource) && !string.IsNullOrWhiteSpace(rawSource)) {
            string formatted = executionService.FormatString(rawSource, context).Trim();
            if (int.TryParse(formatted, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedSource) &&
                parsedSource >= 1 && parsedSource <= laneCount) { return parsedSource; }
        }

        if (context.CurrentEvent is DiceRollGameEvent diceEvent &&
            diceEvent.Roll >= 1 && diceEvent.Roll <= laneCount) { return diceEvent.Roll; }

        return 0;
    }

    private static bool IsBetOnLane(string targetOption, string laneNumberText, string racerName) {
        if (string.IsNullOrWhiteSpace(targetOption)) return false;
        string trimmed = targetOption.Trim();
        if (trimmed.Equals(laneNumberText, StringComparison.OrdinalIgnoreCase)) return true;
        if (trimmed.Equals($"#{laneNumberText}", StringComparison.OrdinalIgnoreCase)) return true;
        return trimmed.Equals(racerName, StringComparison.OrdinalIgnoreCase);
    }

    private static string BuildTrackBar(int position, int length) {
        int clampedPos = Math.Clamp(position, 0, length);
        int aheadCount = Math.Max(0, length - clampedPos - 1);
        string done = new string('=', clampedPos);
        string ahead = new string('.', aheadCount);
        return $"[{done}>.{ahead}|]";
    }

    private int GetIntParam(
        GameActionConfig action,
        string key,
        int fallback,
        GameSessionContext context,
        IGameActionExecutionService executionService,
        int min,
        int max) {

        if (!action.Parameters.TryGetValue(key, out var raw) || string.IsNullOrWhiteSpace(raw)) return Math.Clamp(fallback, min, max);

        string formatted = executionService.FormatString(raw, context);
        return int.TryParse(formatted, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)
            ? Math.Clamp(parsed, min, max)
            : Math.Clamp(fallback, min, max);
    }
}