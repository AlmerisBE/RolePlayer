namespace RolePlayer.Core.GameEngine.Services.Handlers;

using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

public class ChocoboDerbyStandingsHandler : IGameActionHandler {
    public string ActionType => "ChocoboDerbyStandings";

    public void Execute(GameActionConfig action, GameSessionContext context, IGameActionExecutionService executionService) {
        if (!context.Variables.TryGetValue("__derby_positions", out var posObj) || posObj is not Dictionary<int, int> positions ||
            !context.Variables.TryGetValue("__derby_names", out var namesObj) || namesObj is not Dictionary<int, string> names ||
            positions.Count == 0) {
            return;
        }

        string prefix = action.Parameters.TryGetValue("ResultPrefix", out var pfx) && !string.IsNullOrWhiteSpace(pfx)
            ? pfx.Trim()
            : "[Chocobo Derby]";

        int trackLength = ResolveTrackLength(action, context, executionService);
        executionService.RequestBroadcast(BuildStandingsMessage(prefix, positions, names, trackLength));
    }

    public static string BuildStandingsMessage(
        string prefix,
        Dictionary<int, int> positions,
        Dictionary<int, string> names,
        int trackLength) {

        var ordered = positions
            .OrderByDescending(kvp => kvp.Value)
            .ThenBy(kvp => kvp.Key)
            .ToList();

        var entries = new List<string>(ordered.Count);
        int currentRank = 1;
        int? previousPos = null;

        for (int i = 0; i < ordered.Count; i++) {
            int lane = ordered[i].Key;
            int pos = ordered[i].Value;

            if (previousPos.HasValue && pos < previousPos.Value) {
                currentRank = i + 1;
            }
            previousPos = pos;

            string racerName = names.TryGetValue(lane, out var n) ? n : $"Racer #{lane}";
            entries.Add($"{FormatRank(currentRank)} #{lane} {racerName} ({pos}/{trackLength})");
        }

        return $"{prefix} Standings: {string.Join(" | ", entries)}";
    }

    private static string FormatRank(int rank) {
        return rank switch {
            1 => "1st",
            2 => "2nd",
            3 => "3rd",
            _ => $"{rank}th"
        };
    }

    private static int ResolveTrackLength(
        GameActionConfig action,
        GameSessionContext context,
        IGameActionExecutionService executionService) {

        if (action.Parameters.TryGetValue("TrackLength", out var raw) && !string.IsNullOrWhiteSpace(raw)) {
            string formatted = executionService.FormatString(raw, context);
            if (int.TryParse(formatted, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)) {
                return Math.Clamp(parsed, 4, 25);
            }
        }

        if (context.Variables.TryGetValue("derby_track_length", out var varVal) && varVal != null &&
            int.TryParse(Convert.ToString(varVal, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out int fromVar)) {
            return Math.Clamp(fromVar, 4, 25);
        }

        return 10;
    }
}
