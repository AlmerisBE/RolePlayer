namespace RolePlayer.Core.GameEngine.Services.Handlers;

using Microsoft.Extensions.DependencyInjection;
using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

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
    private IGamePersistentStateService? persistentState;

    public string ActionType => "ResolveSlots777";

    [ActivatorUtilitiesConstructor]
    public ResolveSlots777Handler(IBetAmountParser amountParser, IGamePersistentStateService persistentState) {
        this.amountParser = amountParser;
        this.persistentState = persistentState;
    }

    public ResolveSlots777Handler(IBetAmountParser amountParser)
        : this(amountParser, null!) { }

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

        if (!context.Participants.Contains(playerName, StringComparer.OrdinalIgnoreCase)) {
            context.Participants.Add(playerName);
            executionService.RequestParticipantsChange();
        }

        string jackpotVarName = action.Parameters.TryGetValue("JackpotVar", out var rawJpVar)
            ? ExtractVariableKey(rawJpVar)
            : string.Empty;

        long stake = this.ResolvePlayerStake(action, context, executionService, playerName);
        long jackpotPool = ReadVariableLong(context, jackpotVarName, 0L);

        double contributionPercent = this.GetDoubleParam(action, "JackpotContributionPercent", -1.0, context, executionService, 0.0, 100.0);
        long contribution = contributionPercent >= 0.0
            ? (long)Math.Floor(stake * (contributionPercent / 100.0))
            : this.ResolveLongValue(action, "JackpotContribution", context, executionService, 0L);

        double tripleMultiplier = this.GetDoubleParam(action, "TripleMultiplier", 10.0, context, executionService, 1.0, 1000.0);
        double pairMultiplier = this.GetDoubleParam(action, "PairMultiplier", 2.0, context, executionService, 1.0, 1000.0);
        int jackpotNumber = this.GetIntParam(action, "JackpotSymbolNumber", reelSize, context, executionService, 1, reelSize);

        string[] symbols = this.ResolveSymbols(action, context, executionService, reelSize);
        string[] reelLabels = new string[finalReels.Length];
        for (int i = 0; i < finalReels.Length; i++) reelLabels[i] = symbols[(finalReels[i] - 1) % symbols.Length];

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
        long updatedJackpot = jackpotPool + (contribution > 0 ? contribution : 0L);

        if (isJackpot) {
            long baseTriple = stake > 0 ? (long)Math.Round(stake * tripleMultiplier) : 0L;
            totalPayout = baseTriple + jackpotPool;
            updatedJackpot = this.ResolveLongValue(action, "JackpotResetValue", context, executionService, 100_000L);
            outcomeLabel = "JACKPOT 777";
        }
        else if (allMatch) {
            totalPayout = stake > 0 ? (long)Math.Round(stake * tripleMultiplier) : 0L;
            outcomeLabel = $"Triple ({tripleMultiplier.ToString("0.##", CultureInfo.InvariantCulture)}x)";
        }
        else if (hasPair) {
            totalPayout = stake > 0 ? (long)Math.Round(stake * pairMultiplier) : 0L;
            outcomeLabel = $"Pair ({pairMultiplier.ToString("0.##", CultureInfo.InvariantCulture)}x)";
        }

        if (!string.IsNullOrEmpty(jackpotVarName)) context.Variables[jackpotVarName] = updatedJackpot;

        if (this.persistentState != null &&
            action.Parameters.TryGetValue("PersistentJackpotKey", out var persistKey) &&
            !string.IsNullOrWhiteSpace(persistKey)) {

            string resolvedKey = executionService.FormatString(persistKey, context).Trim();
            if (!string.IsNullOrEmpty(resolvedKey)) this.persistentState.SetValue(resolvedKey, updatedJackpot.ToString(CultureInfo.InvariantCulture));
        }

        if (action.Parameters.TryGetValue("ClearPlayerVar", out var clearPlayerVar) && !string.IsNullOrWhiteSpace(clearPlayerVar)) {
            string playerVarKey = ExtractVariableKey(clearPlayerVar);
            if (!string.IsNullOrEmpty(playerVarKey)) context.Variables[playerVarKey] = string.Empty;
        }

        if (action.Parameters.TryGetValue("ClearLeverVar", out var clearLeverVar) && !string.IsNullOrWhiteSpace(clearLeverVar)) {
            string leverVarKey = ExtractVariableKey(clearLeverVar);
            if (!string.IsNullOrEmpty(leverVarKey)) context.Variables[leverVarKey] = false;
        }

        var record = new PayoutRecord {
            PlayerName = playerName,
            BetDescription = $"[{displayReels}]",
            StakeAmount = stake,
            TotalPayout = totalPayout,
            OutcomeLabel = outcomeLabel
        };

        if (!context.Variables.TryGetValue("__slots_player_ledger", out var ledgerObj) || ledgerObj is not Dictionary<string, long> playerLedger) {
            playerLedger = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            context.Variables["__slots_player_ledger"] = playerLedger;
        }

        playerLedger.TryGetValue(playerName, out long previousBalance);
        long updatedBalance = previousBalance + record.NetProfit;
        playerLedger[playerName] = updatedBalance;

        long bankDelta = -record.NetProfit;
        long updatedSessionBank = ReadVariableLong(context, "slots_session_house_bank", 0L) + bankDelta;
        context.Variables["slots_session_house_bank"] = updatedSessionBank;

        string houseBankVar = action.Parameters.TryGetValue("HouseBankVar", out var rawBankVar)
            ? ExtractVariableKey(rawBankVar)
            : string.Empty;

        if (!string.IsNullOrEmpty(houseBankVar)) {
            long updatedHouseBank = ReadVariableLong(context, houseBankVar, 0L) + bankDelta;
            context.Variables[houseBankVar] = updatedHouseBank;

            if (this.persistentState != null &&
                action.Parameters.TryGetValue("PersistentHouseBankKey", out var persistBankKey) &&
                !string.IsNullOrWhiteSpace(persistBankKey)) {

                string resolvedBankKey = executionService.FormatString(persistBankKey, context).Trim();
                if (!string.IsNullOrEmpty(resolvedBankKey)) {
                    this.persistentState.SetValue(resolvedBankKey, updatedHouseBank.ToString(CultureInfo.InvariantCulture));
                }
            }
        }

        context.Variables["slots_last_reels"] = displayReels;
        context.Variables["slots_last_player"] = playerName;
        context.Variables["slots_last_payout"] = totalPayout;
        context.Variables["slots_last_net"] = record.NetProfit;
        context.Variables["slots_last_player_balance"] = updatedBalance;

        context.LastRoundPayouts.Clear();
        context.LastRoundPayouts.Add(record);

        bool keepStake = GetBoolParam(action, "KeepStake", false);
        if (!keepStake) context.ActiveBets.RemoveAll(b => b.PlayerName.Equals(playerName, StringComparison.OrdinalIgnoreCase));
        executionService.RequestBetsChange();
        executionService.RequestPayoutsRecorded(context.LastRoundPayouts.ToArray());

        string prefix = action.Parameters.TryGetValue("ResultPrefix", out var pfx) && !string.IsNullOrWhiteSpace(pfx)
            ? pfx
            : "[Slots 777]";

        string netText = this.FormatSignedAmount(record.NetProfit);
        string balanceText = this.FormatBalanceSummary(updatedBalance);

        string broadcast = isJackpot
            ? $"{prefix} {playerName} pulled [ {displayReels} ] -> JACKPOT! Wins {this.amountParser.Format(totalPayout)}g ({netText}) | Balance: {balanceText}"
            : (totalPayout > 0
                ? $"{prefix} {playerName} pulled [ {displayReels} ] -> {outcomeLabel}! Wins {this.amountParser.Format(totalPayout)}g ({netText}) | Balance: {balanceText}"
                : $"{prefix} {playerName} pulled [ {displayReels} ] -> No match ({netText}). Jackpot is now {this.amountParser.Format(updatedJackpot)}g! | Balance: {balanceText}");

        MessageAudience spinAudience = isJackpot
            ? MessageAudience.Public
            : (action.Parameters.TryGetValue("Audience", out var rawAudience)
                ? MessageAudienceParser.Parse(rawAudience)
                : MessageAudience.Public);

        executionService.RequestBroadcast(broadcast, spinAudience, playerName, (context.CurrentEvent as ChatGameEvent)?.Channel);
    }

    private string FormatSignedAmount(long amount) {
        if (amount > 0) return $"+{this.amountParser.Format(amount)}g";
        if (amount < 0) return $"-{this.amountParser.Format(Math.Abs(amount))}g";
        return "0g";
    }

    private string FormatBalanceSummary(long balance) {
        if (balance > 0) return $"+{this.amountParser.Format(balance)}g (Bank pays)";
        if (balance < 0) return $"-{this.amountParser.Format(Math.Abs(balance))}g (Owes Bank)";
        return "0g (Settled)";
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
            if (context.ActiveBets[i].PlayerName.Equals(playerName, StringComparison.OrdinalIgnoreCase)) sum += context.ActiveBets[i].Amount;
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
        for (int i = 0; i < reelSize; i++) dynamicSymbols[i] = i == reelSize - 1 ? "777" : $"Symbol {i + 1}";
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

    private double GetDoubleParam(
        GameActionConfig action,
        string key,
        double fallback,
        GameSessionContext context,
        IGameActionExecutionService executionService,
        double min,
        double max) {

        if (!action.Parameters.TryGetValue(key, out var raw) || string.IsNullOrWhiteSpace(raw)) return fallback;

        string formatted = executionService.FormatString(raw, context).Trim().Replace(',', '.');
        return double.TryParse(formatted, NumberStyles.Float, CultureInfo.InvariantCulture, out double val)
            ? Math.Clamp(val, min, max)
            : fallback;
    }

    private long ResolveLongValue(
        GameActionConfig action,
        string paramKey,
        GameSessionContext context,
        IGameActionExecutionService executionService,
        long fallback) {

        if (!action.Parameters.TryGetValue(paramKey, out var raw) || string.IsNullOrWhiteSpace(raw)) return fallback;

        string formatted = executionService.FormatString(raw, context).Trim();
        if (string.IsNullOrEmpty(formatted)) return fallback;

        if (long.TryParse(formatted, NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsedLong)) return parsedLong;
        if (this.amountParser.TryParse(formatted, out long parsedAmount)) return parsedAmount;

        return ReadVariableLong(context, ExtractVariableKey(raw), fallback);
    }

    private static long ReadVariableLong(GameSessionContext context, string variableKey, long fallback) {
        if (string.IsNullOrWhiteSpace(variableKey)) return fallback;
        if (!context.Variables.TryGetValue(variableKey, out var val) || val == null) return fallback;

        if (val is long l) return l;
        if (val is int i) return i;
        return long.TryParse(val.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed)
            ? parsed
            : fallback;
    }

    private static string ExtractVariableKey(string rawKey) {
        string trimmed = rawKey.Trim();
        if (trimmed.StartsWith("{Var.", StringComparison.OrdinalIgnoreCase) && trimmed.EndsWith("}", StringComparison.Ordinal))
            return trimmed.Substring(5, trimmed.Length - 6).Trim();

        if (trimmed.StartsWith("Var.", StringComparison.OrdinalIgnoreCase))
            return trimmed.Substring(4).Trim();

        return trimmed;
    }

    private static bool GetBoolParam(GameActionConfig action, string key, bool fallback) {
        if (!action.Parameters.TryGetValue(key, out var raw)) return fallback;
        return bool.TryParse(raw, out bool parsed) ? parsed : fallback;
    }
}