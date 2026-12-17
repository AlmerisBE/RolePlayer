namespace RolePlayer.Core.GameEngine.Services;

using RolePlayer.Core.GameEngine.Contracts;
using System;
using System.Globalization;

public class BetAmountParser : IBetAmountParser {
    private const long MaxAllowedBet = 999_999_999_999L;

    public bool TryParse(string rawInput, out long amount) {
        amount = 0;
        if (string.IsNullOrWhiteSpace(rawInput)) return false;

        string cleaned = rawInput.Trim();

        if (cleaned.EndsWith("gil", StringComparison.OrdinalIgnoreCase))
            cleaned = cleaned.Substring(0, cleaned.Length - 3).Trim();
        else if (cleaned.EndsWith("g", StringComparison.OrdinalIgnoreCase))
            cleaned = cleaned.Substring(0, cleaned.Length - 1).Trim();

        if (string.IsNullOrWhiteSpace(cleaned)) return false;

        double multiplier = 1.0;
        char lastChar = cleaned[cleaned.Length - 1];

        if (lastChar == 'k' || lastChar == 'K') {
            multiplier = 1_000.0;
            cleaned = cleaned.Substring(0, cleaned.Length - 1).Trim();
        }
        else if (lastChar == 'm' || lastChar == 'M') {
            multiplier = 1_000_000.0;
            cleaned = cleaned.Substring(0, cleaned.Length - 1).Trim();
        }

        if (string.IsNullOrWhiteSpace(cleaned)) return false;

        cleaned = cleaned.Replace("_", string.Empty).Replace(" ", string.Empty);

        if (multiplier > 1.0) {
            string normalizedDecimal = cleaned.Replace(',', '.');
            if (!double.TryParse(normalizedDecimal, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double scaledVal))
                return false;

            if (scaledVal <= 0 || double.IsNaN(scaledVal) || double.IsInfinity(scaledVal)) return false;

            double computed = Math.Round(scaledVal * multiplier);
            if (computed < 1.0 || computed > MaxAllowedBet) return false;

            amount = (long)computed;
            return true;
        }

        string integerCandidate = cleaned.Replace(",", string.Empty);
        if (!long.TryParse(integerCandidate, NumberStyles.None, CultureInfo.InvariantCulture, out long parsedInt))
            return false;

        if (parsedInt <= 0 || parsedInt > MaxAllowedBet) return false;

        amount = parsedInt;
        return true;
    }

    public string Format(long amount) => amount.ToString("N0", CultureInfo.InvariantCulture);
}