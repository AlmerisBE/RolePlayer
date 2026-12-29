namespace RolePlayer.Core.GameEngine.Services.Handlers;

using Microsoft.Extensions.DependencyInjection;
using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using System;
using System.Collections.Generic;
using System.Globalization;

public class AdvanceChocoboDerbyHandler : IGameActionHandler {
    private IBetAmountParser amountParser;
    private IGamePersistentStateService? persistentState;

    public string ActionType => "AdvanceChocoboDerby";

    [ActivatorUtilitiesConstructor]
    public AdvanceChocoboDerbyHandler(IBetAmountParser amountParser, IGamePersistentStateService persistentState) {
        this.amountParser = amountParser;
        this.persistentState = persistentState;
    }

    public AdvanceChocoboDerbyHandler(IBetAmountParser amountParser)
        : this(amountParser, null!) { }

    public void Execute(GameActionConfig action, GameSessionContext context, IGameActionExecutionService executionService) {
        if (!context.Variables.TryGetValue("__derby_positions", out var posObj) || posObj is not Dictionary<int, int> positions ||
            !context.Variables.TryGetValue("__derby_names", out var namesObj) || namesObj is not Dictionary<int, string> names) { return; }

        int laneCount = positions.Count;
        if (laneCount == 0) return;

        int trackLength = this.GetIntParam(action, "TrackLength", 10, context, executionService, 4, 25);
        int stepSize = this.GetIntParam(action, "StepSize", 1, context, executionService, 1, 10);

        string prefix = action.Parameters.TryGetValue("ResultPrefix", out var pfx) && !string.IsNullOrWhiteSpace(pfx)
            ? pfx.Trim()
            : "[Chocobo Derby]";

        int targetLane = this.ResolveTargetLane(action, context, executionService, laneCount);
        if (targetLane < 1 || targetLane > laneCount) {
            if (action.Parameters.ContainsKey("LaneSource") && context.CurrentEvent is ChatGameEvent stepChat) {
                executionService.RequestBroadcast(
                    $"{prefix} Invalid lane. Use !step <1..{laneCount}>.",
                    MessageAudience.PrivateToSender,
                    stepChat.Sender,
                    stepChat.Channel);
            }
            return;
        }

        positions.TryGetValue(targetLane, out int currentPos);
        int nextPos = Math.Min(trackLength, currentPos + stepSize);
        positions[targetLane] = nextPos;

        int stepCount = (int)ReadVariableLong(context, "derby_step_count", 0L) + 1;
        context.Variables["derby_step_count"] = stepCount;

        string racerName = names.TryGetValue(targetLane, out var n) ? n : $"Racer #{targetLane}";
        string bar = BuildTrackBar(nextPos, trackLength);

        if (nextPos < trackLength) {
            executionService.RequestBroadcast($"{prefix} #{targetLane} {racerName} advances: {bar} ({nextPos}/{trackLength})");

            int standingsInterval = this.GetIntParam(action, "StandingsInterval", 0, context, executionService, 0, 100);
            if (standingsInterval > 0 && stepCount % standingsInterval == 0) {
                executionService.RequestBroadcast(ChocoboDerbyStandingsHandler.BuildStandingsMessage(prefix, positions, names, trackLength));
            }
            return;
        }

        context.Variables["derby_winner_lane"] = targetLane;
        context.Variables["derby_winner_name"] = racerName;
        context.Variables["derby_has_winner"] = true;
        context.Variables["derby_auto_running"] = false;

        long currentBetsPool = context.TotalPoolAmount;
        string jackpotVar = GetStringParam(action, "JackpotVar");
        string houseBankVar = GetStringParam(action, "HouseBankVar");
        string persistentJackpotKey = GetStringParam(action, "PersistentJackpotKey");
        string persistentHouseBankKey = GetStringParam(action, "PersistentHouseBankKey");

        long priorJackpot = !string.IsNullOrEmpty(jackpotVar) ? ReadVariableLong(context, jackpotVar, 0L) : 0L;
        bool commissionEnabled = this.GetBoolParam(action, "EnableHouseCommission", true, context, executionService);
        int rakePercent = commissionEnabled ? this.GetIntParam(action, "HouseRakePercent", 0, context, executionService, 0, 50) : 0;
        bool rolloverOnNoWinner = this.GetBoolParam(action, "RolloverOnNoWinner", !string.IsNullOrEmpty(jackpotVar), context, executionService);

        long houseCut = rakePercent > 0 && currentBetsPool > 0
            ? (long)Math.Floor(currentBetsPool * (rakePercent / 100.0))
            : 0L;
        long distributablePool = priorJackpot + Math.Max(0L, currentBetsPool - houseCut);

        long updatedHouseBank = 0L;
        if (!string.IsNullOrEmpty(houseBankVar)) {
            updatedHouseBank = ReadVariableLong(context, houseBankVar, 0L) + houseCut;
            context.Variables[houseBankVar] = updatedHouseBank;
            if (this.persistentState != null && !string.IsNullOrEmpty(persistentHouseBankKey)) {
                this.persistentState.SetValue(persistentHouseBankKey, updatedHouseBank.ToString(CultureInfo.InvariantCulture));
            }
        }
        context.Variables["derby_last_house_cut"] = houseCut;
        context.Variables["derby_session_house_bank"] = ReadVariableLong(context, "derby_session_house_bank", 0L) + houseCut;

        if (!context.Variables.TryGetValue("__derby_player_ledger", out var ledgerObj) || ledgerObj is not Dictionary<string, long> playerLedger) {
            playerLedger = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            context.Variables["__derby_player_ledger"] = playerLedger;
        }

        string laneKey = targetLane.ToString(CultureInfo.InvariantCulture);

        long winningStake = 0L;
        for (int i = 0; i < context.ActiveBets.Count; i++) {
            if (IsBetOnLane(context.ActiveBets[i].TargetOption, laneKey, racerName)) winningStake += context.ActiveBets[i].Amount;
        }

        context.LastRoundPayouts.Clear();
        var winnerParts = new List<string>();
        var loserParts = new List<string>();

        foreach (var bet in context.ActiveBets) {
            bool won = IsBetOnLane(bet.TargetOption, laneKey, racerName);
            long payout = 0L;

            if (won && winningStake > 0) {
                double share = (double)bet.Amount / winningStake;
                payout = (long)Math.Floor(distributablePool * share);
            }

            var record = new PayoutRecord {
                PlayerName = bet.PlayerName,
                BetDescription = $"#{bet.TargetOption.TrimStart('#')} ({this.amountParser.Format(bet.Amount)}g)",
                StakeAmount = bet.Amount,
                TotalPayout = payout,
                OutcomeLabel = won ? "Winner" : "Loss"
            };
            context.LastRoundPayouts.Add(record);

            playerLedger.TryGetValue(bet.PlayerName, out long previousBalance);
            playerLedger[bet.PlayerName] = previousBalance + record.NetProfit;

            if (won && payout > 0) {
                string netStr = record.NetProfit >= 0
                    ? $"+{this.amountParser.Format(record.NetProfit)}g"
                    : $"-{this.amountParser.Format(Math.Abs(record.NetProfit))}g";
                winnerParts.Add($"{bet.PlayerName}: {this.amountParser.Format(payout)}g ({netStr})");
            }
            else if (!won && bet.Amount > 0) {
                loserParts.Add($"{bet.PlayerName}: -{this.amountParser.Format(bet.Amount)}g");
            }
        }

        long nextJackpot = 0L;
        if (winningStake == 0 && rolloverOnNoWinner) {
            nextJackpot = distributablePool;
        }

        if (!string.IsNullOrEmpty(jackpotVar)) {
            context.Variables[jackpotVar] = nextJackpot;
            if (this.persistentState != null && !string.IsNullOrEmpty(persistentJackpotKey)) {
                this.persistentState.SetValue(persistentJackpotKey, nextJackpot.ToString(CultureInfo.InvariantCulture));
            }
        }

        context.ActiveBets.Clear();
        executionService.RequestBetsChange();
        executionService.RequestPayoutsRecorded(context.LastRoundPayouts.ToArray(), houseCut);

        var summarySegments = new List<string>();
        if (winnerParts.Count > 0) {
            summarySegments.Add($"Payouts ({this.amountParser.Format(distributablePool)}g pot): {string.Join(" | ", winnerParts)}");
        }
        else {
            summarySegments.Add($"No winning bets on #{targetLane} ({this.amountParser.Format(currentBetsPool)}g bets).");
        }

        if (loserParts.Count > 0) {
            summarySegments.Add($"Losses: {string.Join(" | ", loserParts)}");
        }

        if (houseCut > 0) {
            string bankText = !string.IsNullOrEmpty(houseBankVar)
                ? $"Bank: +{this.amountParser.Format(houseCut)}g (total: {this.amountParser.Format(updatedHouseBank)}g)"
                : $"Bank: +{this.amountParser.Format(houseCut)}g";
            summarySegments.Add(bankText);
        }

        if (winningStake == 0 && rolloverOnNoWinner && nextJackpot > 0) {
            summarySegments.Add($"Jackpot rollover: {this.amountParser.Format(nextJackpot)}g");
        }

        executionService.RequestBroadcast($"{prefix} #{targetLane} {racerName} crosses the finish line! {string.Join(" | ", summarySegments)}");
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

    private static string GetStringParam(GameActionConfig action, string key) {
        return action.Parameters.TryGetValue(key, out var raw) && !string.IsNullOrWhiteSpace(raw)
            ? raw.Trim()
            : string.Empty;
    }

    private static long ReadVariableLong(GameSessionContext context, string key, long fallback) {
        if (string.IsNullOrWhiteSpace(key) || !context.Variables.TryGetValue(key, out var val) || val == null) return fallback;
        if (val is long l) return Math.Max(0L, l);
        if (val is int i) return Math.Max(0L, i);
        return long.TryParse(Convert.ToString(val, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed)
            ? Math.Max(0L, parsed)
            : fallback;
    }

    private bool GetBoolParam(
        GameActionConfig action,
        string key,
        bool fallback,
        GameSessionContext context,
        IGameActionExecutionService executionService) {

        if (!action.Parameters.TryGetValue(key, out var raw) || string.IsNullOrWhiteSpace(raw)) return fallback;

        string formatted = executionService.FormatString(raw, context).Trim();
        if (bool.TryParse(formatted, out bool parsed)) return parsed;
        if (formatted == "1") return true;
        if (formatted == "0") return false;
        return fallback;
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