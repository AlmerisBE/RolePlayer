namespace RolePlayer.API.GameEvents.Services;

using RolePlayer.API.GameEvents.Contracts;
using System;
using System.Text.RegularExpressions;

public class DiceRollParser : IDiceRollParser {
    public bool TryParse(string messageText, out int roll, out int maxRoll) {
        roll = 0;
        maxRoll = 0;

        if (string.IsNullOrWhiteSpace(messageText)) return false;

        var matches = Regex.Matches(messageText, @"\d+");
        if (matches.Count == 0) return false;

        if (matches.Count == 1) {
            roll = int.Parse(matches[0].Value);
            maxRoll = 999;
            return true;
        }

        int firstNum = int.Parse(matches[matches.Count - 2].Value);
        int secondNum = int.Parse(matches[matches.Count - 1].Value);

        bool isReverseFormat = messageText.Contains("dé", StringComparison.OrdinalIgnoreCase) ||
                               messageText.Contains("obtenez", StringComparison.OrdinalIgnoreCase) ||
                               messageText.Contains("obtient", StringComparison.OrdinalIgnoreCase) ||
                               messageText.Contains("jetez", StringComparison.OrdinalIgnoreCase) ||
                               messageText.Contains("面ダイス", StringComparison.OrdinalIgnoreCase) ||
                               Regex.IsMatch(messageText, @"\(1-\d+\)");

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