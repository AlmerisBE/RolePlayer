namespace RolePlayer.Core.GameEngine.Services.Handlers;

using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using System;
using System.Collections.Generic;
using System.Globalization;

public class ResolveSlots777Handler : IGameActionHandler {
    private static readonly string[] DefaultSymbols = {
        "Cherry",
        "Moogle",
        "Chocobo",
        "Cactuar",
        "Tonberry",
        "Gil Coin",
        "777"
    };

    private IBetAmountParser amountParser;

    public string ActionType => "ResolveSlots777";

    public ResolveSlots777Handler(IBetAmountParser amountParser) {
        this.amountParser = amountParser;
    }

    public void Execute(GameActionConfig action, GameSessionContext context, IGameActionExecutionService executionService) {
        if (context.CurrentEvent is not DiceRollGameEvent diceEvent) return;

        string playerName = this.ResolvePlayerName(action, context, executionService);
        if (string.IsNullOrWhiteSpace(playerName)) return;

        int reelSize = this.GetIntParam(action, "ReelSize", Math.Max(2, diceEvent.MaxRoll), context, executionService, 2, 999);
        int reelCount = this.GetIntParam(action, "ReelCount", 3, context, executionService, 2, 5);

        string reelVarKey = $"slots_reels_{playerName}";
        if (!context.Variables.TryGetValue(reelVarKey, out var existingObj) || existingObj is not List<int> reels) {
            reels = new List<int>(reelCount);
            context.Variables[reelVarKey] = reels;
        }

        int clampedRoll = Math.Clamp(diceEvent.Roll, 1, reelSize);
        reels.Add(clampedRoll);

        if (reels.Count < reelCount) return;

        var finalReels = reels.ToArray();
        reels.Clear();

        long stake = this.ResolvePlayerStake(action, context, executionService, playerName);
        long jackpotPool = this.GetLongParam(action, "JackpotVar", context, executionService, 0L);
        long contribution = this.GetLongParam(action, "JackpotContribution", context, executionService, 0L);

        int tripleMultiplier = this.GetIntParam(action, "TripleMultiplier", 10, context, executionService, 1, 1000);
        int pairMultiplier = this.GetIntParam(action, "PairMultiplier", 2, context, executionService, 1, 1000);
        int jackpotNumber = this.GetIntParam(action, "JackpotSymbolNumber", reelSize, context, executionService, 1, reelSize);

        string[] symbols = this.ResolveSymbols(action, context, executionService, reelSize);
        string[] reelLabels = new string[finalReels.Length];
        for (int i = 0; i < finalReels.Length; i++)
            reelLabels[i] = symbols[(finalReels[i] - 1) % symbols.Length];

        string displayReels = string.Join(" | ", reelLabels);

        bool allMatch = true;
        for (int i = 1; i < finalReels.Length; i++) {
            if (finalReels[i] == finalReels[0]) continue;
            allMatch = false;
            break;
        }

        bool isJackpot = allMatch && finalReels[0] == jackpotNumber;
        bool hasPair = !allMatch && HasAnyMatchingPair(finalReels);

        long totalPayout = 0L;
        string outcomeLabel = "Loss";
        long updatedJackpot = jackpotPool;

        if (isJackpot) {
            long baseTriple = stake > 0 ? stake * tripleMultiplier : 0L;
            totalPayout = baseTriple + jackpotPool;
            updatedJackpot = this.GetLongParam(action, "JackpotResetValue", context, executionService, 100_000L);
            outcomeLabel = "JACKPOT 777";
        }
        else if (allMatch) {
            totalPayout = stake > 0 ? stake * tripleMultiplier : 0L;
            if (contribution > 0) updatedJackpot += contribution;
            outcomeLabel = $"Triple ({tripleMultiplier}x)";
        }
        else if (hasPair) {
            totalPayout = stake > 0 ? stake * pairMultiplier : 0L;
            if (contribution > 0) updatedJackpot += contribution;
            outcomeLabel = $"Pair ({pairMultiplier}x)";
        }
        else if (contribution > 0) {
            updatedJackpot += contribution;
        }

        if (action.Parameters.TryGetValue("JackpotVar", out var jpVar) && !string.IsNullOrWhiteSpace(jpVar))
            context.Variables[executionService.FormatString(jpVar, context)] = updatedJackpot;

        context.Variables["slots_last_reels"] = displayReels;
        context.Variables["slots_last_player"] = playerName;
        context.Variables["slots_last_payout"] = totalPayout;

        context.LastRoundPayouts.Clear();
        context.LastRoundPayouts.Add(new PayoutRecord {
            PlayerName = playerName,
            BetDescription = $"[{displayReels}]",
            StakeAmount = stake,
            TotalPayout = totalPayout,
            OutcomeLabel = outcomeLabel
        });

        context.ActiveBets.RemoveAll(b => b.PlayerName.Equals(playerName, StringComparison.OrdinalIgnoreCase));
        executionService.RequestBetsChange();

        string prefix = action.Parameters.TryGetValue("ResultPrefix", out var pfx) && !string.IsNullOrWhiteSpace(pfx)
            ? pfx
            : "[Slots 777]";

        if (isJackpot) {
            executionService.RequestBroadcast($"{prefix} {playerName} pulled [ {displayReels} ] -> JACKPOT! Wins {this.amountParser.Format(totalPayout)}g!");
        }
        else if (totalPayout > 0) {
            executionService.RequestBroadcast($"{prefix} {playerName} pulled [ {displayReels} ] -> {outcomeLabel}! Wins {this.amountParser.Format(totalPayout)}g.");
        }
        else {
            executionService.RequestBroadcast($"{prefix} {playerName} pulled [ {displayReels} ] -> No match. Jackpot is now {this.amountParser.Format(updatedJackpot)}g!");
        }
    }

    private string ResolvePlayerName(GameActionConfig action, GameSessionContext context, IGameActionExecutionService executionService) {
        if (action.Parameters.TryGetValue("PlayerVar", out var pVar) && !string.IsNullOrWhiteSpace(pVar)) {
            string formatted = executionService.FormatString(pVar, context).Trim();
            if (!string.IsNullOrWhiteSpace(formatted)) return formatted;
        }

        if (context.Variables.TryGetValue("slots_active_player", out var activeObj) && activeObj != null) {
            string activeStr = activeObj.ToString()?.Trim() ?? string.Empty;
            if (!string.IsNullOrEmpty(activeStr)) return activeStr;
        }

        return context.CurrentEvent?.Sender ?? string.Empty;
    }

    private long ResolvePlayerStake(
        GameActionConfig action,
        GameSessionContext context,
        IGameActionExecutionService executionService,
        string playerName) {

        long sum = 0L;
        for (int i = context.ActiveBets.Count - 1; i >= 0; i--) {
            if (context.ActiveBets[i].PlayerName.Equals(playerName, StringComparison.OrdinalIgnoreCase))
                sum += context.ActiveBets[i].Amount;
        }

        if (sum > 0) return sum;

        if (action.Parameters.TryGetValue("DefaultStake", out var rawDefault) && !string.IsNullOrWhiteSpace(rawDefault)) {
            string formatted = executionService.FormatString(rawDefault, context);
            if (this.amountParser.TryParse(formatted, out long parsed)) return parsed;
        }

        return 0L;
    }

    private string[] ResolveSymbols(
        GameActionConfig action,
        GameSessionContext context,
        IGameActionExecutionService executionService,
        int reelSize) {

        if (action.Parameters.TryGetValue("Symbols", out var rawSymbols) && !string.IsNullOrWhiteSpace(rawSymbols)) {
            string formatted = executionService.FormatString(rawSymbols, context);
            var parts = formatted.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length > 0) return parts;
        }

        if (reelSize == DefaultSymbols.Length) return DefaultSymbols;

        var dynamicSymbols = new string[reelSize];
        for (int i = 0; i < reelSize; i++)
            dynamicSymbols[i] = i == reelSize - 1 ? "777" : $"Symbol {i + 1}";
        return dynamicSymbols;
    }

    private static bool HasAnyMatchingPair(int[] reels) {
        for (int i = 0; i < reels.Length; i++) {
            for (int j = i + 1; j < reels.Length; j++) {
                if (reels[i] == reels[j]) return true;
            }
        }
        return false;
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
        return int.TryParse(formatted, NumberStyles.Integer, CultureInfo.InvariantCulture, out int val)
            ? Math.Clamp(val, min, max)
            : Math.Clamp(fallback, min, max);
    }

    private long GetLongParam(
        GameActionConfig action,
        string varKeyParam,
        GameSessionContext context,
        IGameActionExecutionService executionService,
        long fallback) {

        if (!action.Parameters.TryGetValue(varKeyParam, out var rawVarName) || string.IsNullOrWhiteSpace(rawVarName))
            return fallback;

        string varName = executionService.FormatString(rawVarName, context).Trim();
        if (!context.Variables.TryGetValue(varName, out var val) || val == null) return fallback;

        if (val is long l) return l;
        if (val is int i) return i;
        return long.TryParse(val.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed)
            ? parsed
            : fallback;
    }
}