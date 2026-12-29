namespace RolePlayer.Core.GameEngine.Services.Handlers;

using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using System;
using System.Collections.Generic;
using System.Globalization;

public class ResolveRouletteHandler : IGameActionHandler {
    private static readonly HashSet<int> RedNumbers = new() {
        1, 3, 5, 7, 9, 12, 14, 16, 18,
        19, 21, 23, 25, 27, 30, 32, 34, 36
    };

    private static readonly HashSet<int> Column1Numbers = new() {
        1, 4, 7, 10, 13, 16, 19, 22, 25, 28, 31, 34
    };

    private static readonly HashSet<int> Column2Numbers = new() {
        2, 5, 8, 11, 14, 17, 20, 23, 26, 29, 32, 35
    };

    private IBetAmountParser amountParser;

    public string ActionType => "ResolveRoulette";

    public ResolveRouletteHandler(IBetAmountParser amountParser) {
        this.amountParser = amountParser;
    }

    public void Execute(GameActionConfig action, GameSessionContext context, IGameActionExecutionService executionService) {
        if (context.CurrentEvent is not DiceRollGameEvent diceEvent) return;

        int rawMax = Math.Max(2, diceEvent.MaxRoll);
        string rawZeroRoll = action.Parameters.TryGetValue("ZeroRollValue", out var zr)
            ? executionService.FormatString(zr, context)
            : rawMax.ToString(CultureInfo.InvariantCulture);

        int zeroRollValue = int.TryParse(rawZeroRoll, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedZero)
            ? parsedZero
            : rawMax;

        int pocket = diceEvent.Roll == zeroRollValue ? 0 : diceEvent.Roll;
        string pocketColor = pocket == 0 ? "Green" : (RedNumbers.Contains(pocket) ? "Red" : "Black");
        string pocketDisplay = pocket == 0 ? "0 (Green)" : $"{pocket} ({pocketColor})";

        context.Variables["roulette_pocket"] = pocket;
        context.Variables["roulette_color"] = pocketColor;
        context.LastRoundPayouts.Clear();

        long totalStaked = 0;
        long totalReturned = 0;
        var winnerSummaries = new List<string>();

        foreach (var bet in context.ActiveBets) {
            totalStaked += bet.Amount;

            bool won = IsBetWinning(bet.TargetOption, pocket, pocketColor);
            int multiplier = won ? this.GetMultiplier(action, bet.TargetOption, pocket, context, executionService) : 0;
            long payout = won ? bet.Amount * multiplier : 0L;
            totalReturned += payout;

            context.LastRoundPayouts.Add(new PayoutRecord {
                PlayerName = bet.PlayerName,
                BetDescription = $"{bet.TargetOption} ({this.amountParser.Format(bet.Amount)}g)",
                StakeAmount = bet.Amount,
                TotalPayout = payout,
                OutcomeLabel = won ? $"Win ({multiplier}x)" : "Loss"
            });

            if (won)
                winnerSummaries.Add($"{bet.PlayerName} [{bet.TargetOption}]: +{this.amountParser.Format(payout)}g");
        }

        context.ActiveBets.Clear();
        executionService.RequestBetsChange();
        executionService.RequestPayoutsRecorded(context.LastRoundPayouts.ToArray());

        context.Variables["roulette_last_winners"] = winnerSummaries.Count > 0
            ? string.Join(" | ", winnerSummaries)
            : "None";

        string resultPrefix = action.Parameters.TryGetValue("ResultPrefix", out var pfx) && !string.IsNullOrWhiteSpace(pfx)
            ? pfx
            : "[Roulette]";

        if (winnerSummaries.Count > 0) {
            executionService.RequestBroadcast($"{resultPrefix} Ball landed on {pocketDisplay}! Winners: {string.Join(" | ", winnerSummaries)}");
        }
        else {
            string noWinMsg = action.Parameters.TryGetValue("NoWinnersMessage", out var nw) && !string.IsNullOrWhiteSpace(nw)
                ? nw
                : "{ResultPrefix} Ball landed on {Pocket}. House takes the {Pool}g pot!";

            string formatted = executionService.FormatString(noWinMsg, context)
                .Replace("{ResultPrefix}", resultPrefix, StringComparison.OrdinalIgnoreCase)
                .Replace("{Pocket}", pocketDisplay, StringComparison.OrdinalIgnoreCase)
                .Replace("{Pool}", this.amountParser.Format(totalStaked), StringComparison.OrdinalIgnoreCase)
                .Replace("{Returned}", this.amountParser.Format(totalReturned), StringComparison.OrdinalIgnoreCase);

            executionService.RequestBroadcast(formatted);
        }
    }

    private int GetMultiplier(
        GameActionConfig action,
        string targetOption,
        int pocket,
        GameSessionContext context,
        IGameActionExecutionService executionService) {

        string normalized = NormalizeOption(targetOption);
        if ((int.TryParse(normalized, NumberStyles.Integer, CultureInfo.InvariantCulture, out int straightNum) &&
             straightNum >= 0 && straightNum <= 36 && straightNum == pocket) ||
            (pocket == 0 && normalized is "zero" or "green" or "vert")) {
            return this.GetIntParam(action, "StraightMultiplier", 36, context, executionService);
        }

        if (normalized is "1st12" or "1-12" or "2nd12" or "13-24" or "3rd12" or "25-36" or "col1" or "c1" or "col2" or "c2" or "col3" or "c3")
            return this.GetIntParam(action, "DozenColumnMultiplier", 3, context, executionService);

        return this.GetIntParam(action, "EvenMoneyMultiplier", 2, context, executionService);
    }

    private int GetIntParam(
        GameActionConfig action,
        string key,
        int fallback,
        GameSessionContext context,
        IGameActionExecutionService executionService) {

        if (!action.Parameters.TryGetValue(key, out var raw) || string.IsNullOrWhiteSpace(raw)) return fallback;
        string formatted = executionService.FormatString(raw, context);
        return int.TryParse(formatted, NumberStyles.Integer, CultureInfo.InvariantCulture, out int val) && val > 0
            ? val
            : fallback;
    }

    public static bool IsValidOption(string targetOption) {
        string option = NormalizeOption(targetOption);
        if (string.IsNullOrEmpty(option)) return false;

        if (int.TryParse(option, NumberStyles.Integer, CultureInfo.InvariantCulture, out int straightNumber))
            return straightNumber >= 0 && straightNumber <= 36;

        return option is
            "zero" or "green" or "vert" or
            "red" or "rouge" or "r" or
            "black" or "noir" or "b" or
            "even" or "pair" or
            "odd" or "impair" or
            "low" or "manque" or "1-18" or
            "high" or "passe" or "19-36" or
            "1st12" or "1-12" or
            "2nd12" or "13-24" or
            "3rd12" or "25-36" or
            "col1" or "c1" or
            "col2" or "c2" or
            "col3" or "c3";
    }

    private static bool IsBetWinning(string targetOption, int pocket, string pocketColor) {
        string option = NormalizeOption(targetOption);
        if (string.IsNullOrEmpty(option)) return false;

        if (int.TryParse(option, NumberStyles.Integer, CultureInfo.InvariantCulture, out int straightNumber))
            return straightNumber >= 0 && straightNumber <= 36 && straightNumber == pocket;

        if (pocket == 0) return option is "0" or "zero" or "green" or "vert";

        return option switch {
            "red" or "rouge" or "r" => pocketColor == "Red",
            "black" or "noir" or "b" => pocketColor == "Black",
            "even" or "pair" => pocket % 2 == 0,
            "odd" or "impair" => pocket % 2 == 1,
            "low" or "manque" or "1-18" => pocket >= 1 && pocket <= 18,
            "high" or "passe" or "19-36" => pocket >= 19 && pocket <= 36,
            "1st12" or "1-12" => pocket >= 1 && pocket <= 12,
            "2nd12" or "13-24" => pocket >= 13 && pocket <= 24,
            "3rd12" or "25-36" => pocket >= 25 && pocket <= 36,
            "col1" or "c1" => Column1Numbers.Contains(pocket),
            "col2" or "c2" => Column2Numbers.Contains(pocket),
            "col3" or "c3" => !Column1Numbers.Contains(pocket) && !Column2Numbers.Contains(pocket),
            _ => false
        };
    }

    private static string NormalizeOption(string raw) {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        return raw.Trim().ToLowerInvariant().Replace("_", string.Empty);
    }
}