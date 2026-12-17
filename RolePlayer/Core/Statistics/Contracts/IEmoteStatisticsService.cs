namespace RolePlayer.Core.Statistics.Contracts;

using RolePlayer.Core.Statistics.Models;
using System;
using System.Collections.Generic;

public interface IEmoteStatisticsService {
    event Action? StatisticsChanged;

    int TotalEmoteExecutions { get; }
    int TotalModdedExecutions { get; }
    int SessionEmoteExecutions { get; }
    int DistinctEmotesUsedCount { get; }
    int DistinctModsUsedCount { get; }

    IReadOnlyList<EmoteUsageSummary> GetTopEmotes(int maxCount = 0);
    IReadOnlyList<ModUsageSummary> GetTopMods(int maxCount = 0);
    int GetEmotePlayCount(uint emoteId);

    void ResetCharacterStatistics();
    void ResetSessionStatistics();
}