namespace RolePlayer.API.GameEvents.Services;

using RolePlayer.API.GameEvents.Contracts;
using System;
using System.Text.RegularExpressions;

public partial class DiceRollParser : IDiceRollParser {
    [GeneratedRegex(@"\d+", RegexOptions.CultureInvariant)]
    private static partial Regex DigitsRegex();

    [GeneratedRegex(@"\(1-\d+\)", RegexOptions.CultureInvariant)]
    private static partial Regex RangeDiceRegex();

    public bool TryParse(string messageText, out int roll, out int maxRoll) {
        roll = 0;
        maxRoll = 0;

        if (string.IsNullOrWhiteSpace(messageText)) return false;

        var matches = DigitsRegex().Matches(messageText);
        if (matches.Count == 0) return false;

        if (matches.Count == 1) {
            if (!int.TryParse(matches[0].ValueSpan, out roll)) return false;
            maxRoll = 999;
            return true;
        }

        if (!int.TryParse(matches[matches.Count - 2].ValueSpan, out int firstNum)) return false;
        if (!int.TryParse(matches[matches.Count - 1].ValueSpan, out int secondNum)) return false;

        bool isReverseFormat = messageText.Contains("dé", StringComparison.OrdinalIgnoreCase) ||
                               messageText.Contains("obtenez", StringComparison.OrdinalIgnoreCase) ||
                               messageText.Contains("obtient", StringComparison.OrdinalIgnoreCase) ||
                               messageText.Contains("jetez", StringComparison.OrdinalIgnoreCase) ||
                               messageText.Contains("面ダイス", StringComparison.OrdinalIgnoreCase) ||
                               RangeDiceRegex().IsMatch(messageText);

        if (isReverseFormat) {
            maxRoll = firstNum;
            roll = secondNum;
        }
        else {
            roll = firstNum;
            maxRoll = secondNum;
        }

        return true;
    }
}