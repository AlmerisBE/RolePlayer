namespace RolePlayer.UI.Statistics.Contracts;

using RolePlayer.Core.Statistics.Models;
using RolePlayer.UI.Statistics.Models;
using System;
using System.Collections.Generic;

public interface IStatisticsPresenter : IDisposable {
    string SearchQuery { get; set; }
    StatisticsSortMode SortMode { get; set; }

    int TotalEmoteExecutions { get; }
    int TotalModdedExecutions { get; }
    int SessionEmoteExecutions { get; }
    int DistinctEmotesUsedCount { get; }
    int DistinctModsUsedCount { get; }

    IReadOnlyList<EmoteUsageSummary> FilteredEmotes { get; }
    IReadOnlyList<ModUsageSummary> FilteredMods { get; }

    void Refresh();
    void RefreshLiveDurationsIfActive();
    void ResetAllStatistics();
}