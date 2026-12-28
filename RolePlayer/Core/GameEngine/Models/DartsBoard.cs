namespace RolePlayer.Core.GameEngine.Models;

using System;
using System.Globalization;
using System.Text.RegularExpressions;

public enum DartRing {
    Miss,
    Single,
    Double,
    Triple,
    OuterBull,
    Bullseye
}

public readonly record struct DartTarget(DartRing Ring, int Sector) {
    public int Points => this.Ring switch {
        DartRing.Miss => 0,
        DartRing.Single => this.Sector,
        DartRing.Double => this.Sector * 2,
        DartRing.Triple => this.Sector * 3,
        DartRing.OuterBull => 25,
        DartRing.Bullseye => 50,
        _ => 0
    };

    public bool IsDoubleOutValid => this.Ring == DartRing.Double || this.Ring == DartRing.Bullseye;

    public string Code => this.Ring switch {
        DartRing.Miss => "MISS",
        DartRing.Single => $"S{this.Sector}",
        DartRing.Double => $"D{this.Sector}",
        DartRing.Triple => $"T{this.Sector}",
        DartRing.OuterBull => "25 (Outer Bull)",
        DartRing.Bullseye => "50 (BULL)",
        _ => "MISS"
    };

    public string ShortCode => this.Ring switch {
        DartRing.Miss => "MISS",
        DartRing.Single => $"S{this.Sector}",
        DartRing.Double => $"D{this.Sector}",
        DartRing.Triple => $"T{this.Sector}",
        DartRing.OuterBull => "25",
        DartRing.Bullseye => "BULL",
        _ => "MISS"
    };

    public static DartTarget Miss => new(DartRing.Miss, 0);
    public static DartTarget OuterBull => new(DartRing.OuterBull, 25);
    public static DartTarget Bullseye => new(DartRing.Bullseye, 50);
    public static DartTarget Single(int sector) => new(DartRing.Single, sector);
    public static DartTarget Double(int sector) => new(DartRing.Double, sector);
    public static DartTarget Triple(int sector) => new(DartRing.Triple, sector);
}

public enum DartThrowOutcomeKind {
    Hit,
    Bust,
    LegWon
}

public readonly record struct DartScoreEvaluation(DartThrowOutcomeKind Kind, int NewScore);

public static class DartsBoard {
    // Official clockwise dartboard sector order starting at 20 (top)
    public static readonly int[] SectorOrder = {
        20, 1, 18, 4, 13, 6, 10, 15, 2, 17,
        3, 19, 7, 16, 8, 11, 14, 9, 12, 5
    };

    private static readonly Regex CompactTargetRegex = new(@"^(?<prefix>[sdt])(?<num>\d{1,2})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex NumberOnlyRegex = new(@"^(?<num>\d{1,2})$", RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex WordFirstRegex = new(@"^(?<word>single|simple|s|double|d|triple|treble|t)\s+(?<num>\d{1,2})$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);
    private static readonly Regex NumberFirstRegex = new(@"^(?<num>\d{1,2})\s+(?<word>single|simple|s|double|d|triple|treble|t)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>
    /// Parses a player's aim argument. Accepts concise codes (T13, D16, S20, 20, 25, 50, BULL)
    /// as well as natural phrasing (13 triple, triple 13, double 16, 16 double, simple 20, outer bull, bullseye).
    /// Returns true with isAuto = true for "auto".
    /// </summary>
    public static bool TryParseTarget(string? rawInput, out DartTarget target, out bool isAuto) {
        target = DartTarget.Miss;
        isAuto = false;

        if (string.IsNullOrWhiteSpace(rawInput)) return false;

        string normalized = Regex.Replace(rawInput.Trim(), @"\s+", " ").ToLowerInvariant();

        if (normalized is "auto" or "default" or "defaut" or "défaut") {
            isAuto = true;
            return true;
        }

        if (normalized is "50" or "bull" or "bullseye" or "db" or "double bull" or "bull double" or "centre" or "center") {
            target = DartTarget.Bullseye;
            return true;
        }

        if (normalized is "25" or "ob" or "sb" or "outer" or "outer bull" or "simple bull" or "single bull" or "bull simple") {
            target = DartTarget.OuterBull;
            return true;
        }

        var numMatch = NumberOnlyRegex.Match(normalized);
        if (numMatch.Success && TryParseSector(numMatch.Groups["num"].Value, out int sectorOnly)) {
            target = DartTarget.Single(sectorOnly);
            return true;
        }

        var compactMatch = CompactTargetRegex.Match(normalized);
        if (compactMatch.Success && TryParseSector(compactMatch.Groups["num"].Value, out int compactSector)) {
            target = FromRingWord(compactMatch.Groups["prefix"].Value, compactSector);
            return true;
        }

        var wordFirst = WordFirstRegex.Match(normalized);
        if (wordFirst.Success && TryParseSector(wordFirst.Groups["num"].Value, out int wfSector)) {
            target = FromRingWord(wordFirst.Groups["word"].Value, wfSector);
            return true;
        }

        var numFirst = NumberFirstRegex.Match(normalized);
        if (numFirst.Success && TryParseSector(numFirst.Groups["num"].Value, out int nfSector)) {
            target = FromRingWord(numFirst.Groups["word"].Value, nfSector);
            return true;
        }

        return false;
    }

    public static (int Left, int Right) GetAdjacentSectors(int sector) {
        int index = Array.IndexOf(SectorOrder, sector);
        if (index < 0) return (5, 1);

        int leftIndex = (index - 1 + SectorOrder.Length) % SectorOrder.Length;
        int rightIndex = (index + 1) % SectorOrder.Length;
        return (SectorOrder[leftIndex], SectorOrder[rightIndex]);
    }

    /// <summary>
    /// Deterministically resolves a /random 100 (or /dice 100) precision roll (1..100)
    /// against the aimed target using realistic board geometry and adjacent sector deflections.
    /// </summary>
    public static DartTarget ResolveThrow(DartTarget aimed, int roll) {
        int clamped = Math.Clamp(roll, 1, 100);

        switch (aimed.Ring) {
            case DartRing.Single: {
                var (left, right) = GetAdjacentSectors(aimed.Sector);
                if (clamped >= 36) return DartTarget.Single(aimed.Sector);   // 65% exact
                if (clamped >= 24) return DartTarget.Single(right);          // 12% right adjacent
                if (clamped >= 11) return DartTarget.Single(left);           // 13% left adjacent
                if (clamped >= 9) return DartTarget.Triple(aimed.Sector);    // 2% vertical drift into Triple
                if (clamped >= 6) return DartTarget.Double(aimed.Sector);    // 3% vertical drift into Double
                return DartTarget.Miss;                                      // 5% miss
            }

            case DartRing.Triple: {
                var (left, right) = GetAdjacentSectors(aimed.Sector);
                if (clamped >= 71) return DartTarget.Triple(aimed.Sector);   // 30% exact
                if (clamped >= 26) return DartTarget.Single(aimed.Sector);   // 45% single same sector
                if (clamped >= 16) return DartTarget.Single(right);          // 10% right adjacent
                if (clamped >= 6) return DartTarget.Single(left);            // 10% left adjacent
                return DartTarget.Miss;                                      // 5% miss
            }

            case DartRing.Double: {
                var (left, right) = GetAdjacentSectors(aimed.Sector);
                if (clamped >= 66) return DartTarget.Double(aimed.Sector);   // 35% exact
                if (clamped >= 31) return DartTarget.Single(aimed.Sector);   // 35% single same sector
                if (clamped >= 24) return DartTarget.Single(right);          // 7% right adjacent
                if (clamped >= 16) return DartTarget.Single(left);           // 8% left adjacent
                return DartTarget.Miss;                                      // 15% miss (outside wire)
            }

            case DartRing.OuterBull: {
                if (clamped >= 51) return DartTarget.OuterBull;              // 50% exact
                if (clamped >= 41) return DartTarget.Bullseye;               // 10% drift to center
                if (clamped >= 11) return DartTarget.Single(((clamped - 11) % 20) + 1); // 30% deterministic single 1..20
                return DartTarget.Miss;                                      // 10% miss
            }

            case DartRing.Bullseye: {
                if (clamped >= 81) return DartTarget.Bullseye;               // 20% exact
                if (clamped >= 41) return DartTarget.OuterBull;              // 40% outer bull
                if (clamped >= 11) return DartTarget.Single(((clamped - 11) % 20) + 1); // 30% deterministic single 1..20
                return DartTarget.Miss;                                      // 10% miss
            }

            default:
                return DartTarget.Miss;
        }
    }

    /// <summary>
    /// Evaluates the new score and determines whether the throw wins the leg, busts, or continues.
    /// In Double Out mode, reaching 0 without a Double/Bullseye or landing on 1 is a Bust.
    /// </summary>
    public static DartScoreEvaluation EvaluateScore(int currentScore, int turnStartScore, DartTarget impact, bool doubleOut) {
        int candidate = currentScore - impact.Points;

        if (candidate < 0) return new DartScoreEvaluation(DartThrowOutcomeKind.Bust, turnStartScore);

        if (candidate == 0) {
            if (!doubleOut || impact.IsDoubleOutValid) {
                return new DartScoreEvaluation(DartThrowOutcomeKind.LegWon, 0);
            }
            return new DartScoreEvaluation(DartThrowOutcomeKind.Bust, turnStartScore);
        }

        if (doubleOut && candidate == 1) {
            return new DartScoreEvaluation(DartThrowOutcomeKind.Bust, turnStartScore);
        }

        return new DartScoreEvaluation(DartThrowOutcomeKind.Hit, candidate);
    }

    /// <summary>
    /// Computes a smart default target when the player rolls directly without calling !aim.
    /// </summary>
    public static DartTarget ComputeAutoAim(int remainingScore, bool doubleOut) {
        if (remainingScore <= 0) return DartTarget.Triple(20);

        if (doubleOut) {
            if (remainingScore == 50) return DartTarget.Bullseye;
            if (remainingScore <= 40) {
                if (remainingScore % 2 == 0) return DartTarget.Double(remainingScore / 2);
                return DartTarget.Single(1);
            }
            if (remainingScore <= 60) {
                int to40 = remainingScore - 40;
                if (to40 is >= 1 and <= 20) return DartTarget.Single(to40);
                int to32 = remainingScore - 32;
                if (to32 is >= 1 and <= 20) return DartTarget.Single(to32);
            }
            return DartTarget.Triple(20);
        }

        // Straight Out auto-aim
        if (remainingScore > 60) return DartTarget.Triple(20);
        if (remainingScore == 50) return DartTarget.Bullseye;
        if (remainingScore == 25) return DartTarget.OuterBull;
        if (remainingScore <= 20) return DartTarget.Single(remainingScore);
        if (remainingScore % 3 == 0 && remainingScore / 3 <= 20) return DartTarget.Triple(remainingScore / 3);
        if (remainingScore % 2 == 0 && remainingScore / 2 <= 20) return DartTarget.Double(remainingScore / 2);

        // No single-dart exact finish (e.g. 59, 58, 56, 55, 53, 52, 49, 47, 46, 44, 43, 41, 37, 35, 31, 29, 23)
        // Pick the highest valid triple/double/single strictly under remainingScore
        int bestTriple = remainingScore / 3;
        if (bestTriple is >= 1 and <= 20 && bestTriple * 3 < remainingScore) {
            return DartTarget.Triple(bestTriple);
        }
        int bestDouble = remainingScore / 2;
        if (bestDouble is >= 1 and <= 20 && bestDouble * 2 < remainingScore) {
            return DartTarget.Double(bestDouble);
        }
        return DartTarget.Single(Math.Min(20, remainingScore - 1));
    }

    private static bool TryParseSector(string raw, out int sector) {
        return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out sector) && sector is >= 1 and <= 20;
    }

    private static DartTarget FromRingWord(string word, int sector) {
        return word.ToLowerInvariant() switch {
            "d" or "double" => DartTarget.Double(sector),
            "t" or "triple" or "treble" => DartTarget.Triple(sector),
            _ => DartTarget.Single(sector)
        };
    }
}
