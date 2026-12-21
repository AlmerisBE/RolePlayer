namespace RolePlayer.Core.GameEngine.Services.Handlers;

using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using System;
using System.Collections.Generic;
using System.Globalization;

public class InitChocoboDerbyHandler : IGameActionHandler {
    private static readonly string[] DefaultRacers = {
        "Crimson Dash",
        "Moogle Express",
        "Cactuar Spike",
        "Midnight Feather"
    };

    public string ActionType => "InitChocoboDerby";

    public void Execute(GameActionConfig action, GameSessionContext context, IGameActionExecutionService executionService) {
        int laneCount = this.GetIntParam(action, "LaneCount", 4, context, executionService, 2, 8);
        int trackLength = this.GetIntParam(action, "TrackLength", 10, context, executionService, 4, 25);

        string[] names = this.ResolveRacerNames(action, context, executionService, laneCount);

        var positions = new Dictionary<int, int>(laneCount);
        var racerNames = new Dictionary<int, string>(laneCount);

        for (int lane = 1; lane <= laneCount; lane++) {
            positions[lane] = 0;
            racerNames[lane] = names[lane - 1];
        }

        context.Variables["__derby_positions"] = positions;
        context.Variables["__derby_names"] = racerNames;
        context.Variables["derby_lane_count"] = laneCount;
        context.Variables["derby_track_length"] = trackLength;
        context.Variables["derby_winner_lane"] = 0;
        context.Variables["derby_winner_name"] = string.Empty;
        context.Variables["derby_has_winner"] = false;
        context.Variables["derby_auto_running"] = false;
        context.Variables["derby_step_count"] = 0;
        context.LastRoundPayouts.Clear();

        string prefix = action.Parameters.TryGetValue("ResultPrefix", out var pfx) && !string.IsNullOrWhiteSpace(pfx)
            ? pfx.Trim()
            : "[Chocobo Derby]";

        var roster = new List<string>(laneCount);
        for (int lane = 1; lane <= laneCount; lane++)
            roster.Add($"#{lane} {racerNames[lane]}");

        long jackpot = ReadJackpot(action, context);
        string jackpotPrefix = jackpot > 0 ? $"Jackpot: {jackpot.ToString("N0", CultureInfo.InvariantCulture)}g | " : string.Empty;

        executionService.RequestBroadcast($"{prefix} {jackpotPrefix}Racers ready ({trackLength} steps): {string.Join(" | ", roster)}. Bet with !bet <amount> <1..{laneCount}>!");
    }

    private static long ReadJackpot(GameActionConfig action, GameSessionContext context) {
        if (!action.Parameters.TryGetValue("JackpotVar", out var rawKey) || string.IsNullOrWhiteSpace(rawKey)) return 0L;
        string key = rawKey.Trim();
        if (!context.Variables.TryGetValue(key, out var val) || val == null) return 0L;
        if (val is long l) return Math.Max(0L, l);
        if (val is int i) return Math.Max(0L, i);
        return long.TryParse(Convert.ToString(val, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed)
            ? Math.Max(0L, parsed)
            : 0L;
    }

    private string[] ResolveRacerNames(
        GameActionConfig action,
        GameSessionContext context,
        IGameActionExecutionService executionService,
        int laneCount) {

        var result = new string[laneCount];
        string[] configured = Array.Empty<string>();

        if (action.Parameters.TryGetValue("RacerNames", out var rawNames) && !string.IsNullOrWhiteSpace(rawNames)) {
            string formatted = executionService.FormatString(rawNames, context);
            configured = formatted.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }

        for (int i = 0; i < laneCount; i++) {
            if (i < configured.Length && !string.IsNullOrWhiteSpace(configured[i]))
                result[i] = configured[i];
            else if (i < DefaultRacers.Length)
                result[i] = DefaultRacers[i];
            else
                result[i] = $"Racer #{i + 1}";
        }

        return result;
    }

    private int GetIntParam(
        GameActionConfig action,
        string key,
        int fallback,
        GameSessionContext context,
        IGameActionExecutionService executionService,
        int min,
        int max) {

        if (!action.Parameters.TryGetValue(key, out var raw) || string.IsNullOrWhiteSpace(raw))
            return Math.Clamp(fallback, min, max);

        string formatted = executionService.FormatString(raw, context);
        return int.TryParse(formatted, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)
            ? Math.Clamp(parsed, min, max)
            : Math.Clamp(fallback, min, max);
    }
}