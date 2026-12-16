namespace RolePlayer.API.GameData.Providers;

using Dalamud.Game;
using Dalamud.Plugin.Services;
using Lumina.Excel;
using Lumina.Excel.Sheets;
using RolePlayer.API.GameEvents.Contracts;
using RolePlayer.Core.Logging.Contracts;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

public partial class LuminaDicePatternProvider : IDicePatternProvider {
    private IDataManager dataManager;
    private ILoggerService logger;

    [GeneratedRegex(@"[\x00-\x1F]+", RegexOptions.CultureInvariant)]
    private static partial Regex ControlCharactersRegex();

    [GeneratedRegex(@"^(?:lancer de dé\s*!|random\s*!|dice\s*!|würfel|ダイス).*?\d+.*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex UniversalDiceFallbackRegex();

    [GeneratedRegex(@"^vous jetez les dés et obtenez \d+.*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FrenchRandomFallbackRegex();

    [GeneratedRegex(@"^you roll a \d+.*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex EnglishRandomFallbackRegex();

    public LuminaDicePatternProvider(IDataManager dataManager, ILoggerService logger) {
        this.dataManager = dataManager;
        this.logger = logger;
    }

    public IReadOnlyList<Regex> GetLocalizedDicePatterns() {
        var patterns = new List<Regex>();

        var enSheet = this.dataManager.GetExcelSheet<LogMessage>(ClientLanguage.English);
        var localSheet = this.dataManager.GetExcelSheet<LogMessage>();

        if (localSheet != null) {
            var diceIds = new HashSet<uint> { 856, 1231, 3887, 5180 };
            CollectEnglishDiceMessageIds(enSheet, diceIds);

            foreach (var id in diceIds) {
                var row = localSheet.GetRowOrDefault(id);
                if (!row.HasValue) continue;

                string rawLocal = row.Value.Text.ToString();
                if (string.IsNullOrWhiteSpace(rawLocal)) continue;

                var parts = ControlCharactersRegex().Split(rawLocal);
                var escapedParts = parts.Where(p => !string.IsNullOrWhiteSpace(p)).Select(Regex.Escape).ToList();

                if (escapedParts.Count == 0) continue;

                string patternStr = @"^\s*" + string.Join(".*?", escapedParts) + @"\s*$";

                try {
                    patterns.Add(new Regex(patternStr, RegexOptions.IgnoreCase | RegexOptions.Compiled | RegexOptions.CultureInvariant));
                    this.logger.Info($"[LuminaDicePattern] Compiled strict regex for ID {id}: {patternStr}");
                }
                catch (Exception ex) {
                    this.logger.Error(ex, $"[LuminaDicePattern] Failed to compile regex for ID {id}");
                }
            }
        }

        // Always append source-generated fallbacks for /dice AutoTranslate payloads and universal /random forms
        patterns.Add(UniversalDiceFallbackRegex());
        patterns.Add(FrenchRandomFallbackRegex());
        patterns.Add(EnglishRandomFallbackRegex());

        return patterns;
    }

    private static void CollectEnglishDiceMessageIds(ExcelSheet<LogMessage>? enSheet, HashSet<uint> diceIds) {
        if (enSheet == null) return;

        foreach (var row in enSheet) {
            string rawEn = row.Text.ExtractText();
            bool hasDiceKeyword = rawEn.Contains("random!", StringComparison.OrdinalIgnoreCase) ||
                                  rawEn.Contains("dice!", StringComparison.OrdinalIgnoreCase);

            if (hasDiceKeyword && rawEn.Contains("roll", StringComparison.OrdinalIgnoreCase))
                diceIds.Add(row.RowId);
        }
    }
}