namespace RolePlayer.Core.GameEngine.Services.Handlers;

using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

public class Slots777LedgerHandler : IGameActionHandler {
    private IBetAmountParser amountParser;

    public string ActionType => "Slots777Ledger";

    public Slots777LedgerHandler(IBetAmountParser amountParser) {
        this.amountParser = amountParser;
    }

    public void Execute(GameActionConfig action, GameSessionContext context, IGameActionExecutionService executionService) {
        string prefix = action.Parameters.TryGetValue("ResultPrefix", out var pfx) && !string.IsNullOrWhiteSpace(pfx)
            ? pfx.Trim()
            : "[Slots 777]";

        string mode = action.Parameters.TryGetValue("Mode", out var m) && !string.IsNullOrWhiteSpace(m)
            ? m.Trim()
            : "Summary";

        if (!context.Variables.TryGetValue("__slots_player_ledger", out var ledgerObj) || ledgerObj is not Dictionary<string, long> ledger) {
            ledger = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            context.Variables["__slots_player_ledger"] = ledger;
        }

        if (mode.Equals("Cashout", StringComparison.OrdinalIgnoreCase)) {
            this.ExecuteCashout(prefix, ledger, context, executionService);
            return;
        }

        this.ExecuteSummary(prefix, ledger, context, executionService);
    }

    private void ExecuteSummary(
        string prefix,
        Dictionary<string, long> ledger,
        GameSessionContext context,
        IGameActionExecutionService executionService) {

        string requestedPlayer = context.CurrentEvent is ChatGameEvent chat && !string.IsNullOrWhiteSpace(chat.RawArguments)
            ? chat.RawArguments.Trim()
            : string.Empty;

        long sessionBank = ReadSignedVariableLong(context, "slots_session_house_bank", 0L);
        long totalBank = ReadSignedVariableLong(context, "slots_house_bank", 0L);
        long jackpot = ReadSignedVariableLong(context, "jackpot", 0L);

        if (!string.IsNullOrEmpty(requestedPlayer)) {
            string matchedKey = ledger.Keys.FirstOrDefault(k => k.Equals(requestedPlayer, StringComparison.OrdinalIgnoreCase)) ?? requestedPlayer;
            ledger.TryGetValue(matchedKey, out long bal);
            executionService.RequestBroadcast($"{prefix} Balance {matchedKey}: {this.FormatBalanceAction(bal)}.");
            return;
        }

        var nonZeroEntries = ledger
            .Where(kvp => kvp.Value != 0)
            .OrderByDescending(kvp => kvp.Value)
            .ThenBy(kvp => kvp.Key, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var segments = new List<string>();
        if (nonZeroEntries.Count > 0) {
            foreach (var entry in nonZeroEntries) {
                segments.Add($"{entry.Key}: {this.FormatBalanceSummary(entry.Value)}");
            }
        }
        else {
            segments.Add("All player balances settled (0g)");
        }

        string bankSegment = totalBank != sessionBank
            ? $"Bank: {this.FormatSignedAmount(sessionBank)} (total: {this.FormatSignedAmount(totalBank)})"
            : $"Bank: {this.FormatSignedAmount(sessionBank)}";

        segments.Add(bankSegment);
        segments.Add($"Jackpot: {this.amountParser.Format(jackpot)}g");

        executionService.RequestBroadcast($"{prefix} Session Ledger — {string.Join(" | ", segments)}");
    }

    private void ExecuteCashout(
        string prefix,
        Dictionary<string, long> ledger,
        GameSessionContext context,
        IGameActionExecutionService executionService) {

        string targetPlayer = string.Empty;
        if (context.CurrentEvent is ChatGameEvent chat) {
            targetPlayer = !string.IsNullOrWhiteSpace(chat.RawArguments)
                ? chat.RawArguments.Trim()
                : chat.Sender.Trim();
        }
        else if (context.CurrentEvent != null) {
            targetPlayer = context.CurrentEvent.Sender.Trim();
        }

        if (string.IsNullOrWhiteSpace(targetPlayer)) return;

        string matchedKey = ledger.Keys.FirstOrDefault(k => k.Equals(targetPlayer, StringComparison.OrdinalIgnoreCase)) ?? targetPlayer;
        ledger.TryGetValue(matchedKey, out long balance);

        if (balance == 0L) {
            executionService.RequestBroadcast($"{prefix} Cashout {matchedKey}: Balance is already 0g.");
            return;
        }

        ledger[matchedKey] = 0L;
        executionService.RequestBetsChange();

        executionService.RequestBroadcast($"{prefix} Cashout {matchedKey}: {this.FormatBalanceAction(balance)} (balance reset to 0g).");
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

    private string FormatBalanceAction(long balance) {
        if (balance > 0) return $"Bank pays +{this.amountParser.Format(balance)}g";
        if (balance < 0) return $"Player owes {this.amountParser.Format(Math.Abs(balance))}g to Bank";
        return "0g (settled)";
    }

    private static long ReadSignedVariableLong(GameSessionContext context, string key, long fallback) {
        if (string.IsNullOrWhiteSpace(key) || !context.Variables.TryGetValue(key, out var val) || val == null) return fallback;
        if (val is long l) return l;
        if (val is int i) return i;
        return long.TryParse(Convert.ToString(val, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed)
            ? parsed
            : fallback;
    }
}
