namespace RolePlayer.UI.Statistics.Presenters;

using Microsoft.Extensions.DependencyInjection;
using RolePlayer.Core.Configuration.Contracts;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.Core.Statistics.Contracts;
using RolePlayer.Core.Statistics.Models;
using RolePlayer.UI.Statistics.Contracts;
using RolePlayer.UI.Statistics.Models;
using System;
using System.Collections.Generic;
using System.Linq;

public class StatisticsPresenter : IStatisticsPresenter {
    private IEmoteStatisticsService statisticsService;
    private IEmoteCache emoteCache;
    private IActiveEmoteTracker activeEmoteTracker;
    private IConfigurationService configService;
    private Func<DateTime> utcNowProvider;

    private string searchQuery = string.Empty;
    private StatisticsSortMode sortMode = StatisticsSortMode.PlayCount;
    private List<EmoteUsageSummary> filteredEmotes = new();
    private List<ModUsageSummary> filteredMods = new();
    private DateTime lastLiveRefreshUtc = DateTime.MinValue;
    private bool isDisposed = false;

    public int TotalEmoteExecutions => this.statisticsService.TotalEmoteExecutions;
    public int TotalModdedExecutions => this.statisticsService.TotalModdedExecutions;
    public int SessionEmoteExecutions => this.statisticsService.SessionEmoteExecutions;
    public int DistinctEmotesUsedCount => this.statisticsService.DistinctEmotesUsedCount;
    public int DistinctModsUsedCount => this.statisticsService.DistinctModsUsedCount;

    public IReadOnlyList<EmoteUsageSummary> FilteredEmotes => this.filteredEmotes;
    public IReadOnlyList<ModUsageSummary> FilteredMods => this.filteredMods;

    public string SearchQuery {
        get => this.searchQuery;
        set {
            if (this.searchQuery == value) return;
            this.searchQuery = value;
            this.Refresh();
        }
    }

    public StatisticsSortMode SortMode {
        get => this.sortMode;
        set {
            if (this.sortMode == value) return;
            this.sortMode = value;
            this.Refresh();
        }
    }

    [ActivatorUtilitiesConstructor]
    public StatisticsPresenter(
        IEmoteStatisticsService statisticsService,
        IEmoteCache emoteCache,
        IActiveEmoteTracker activeEmoteTracker,
        IConfigurationService configService)
        : this(statisticsService, emoteCache, activeEmoteTracker, configService, null) { }

    public StatisticsPresenter(
        IEmoteStatisticsService statisticsService,
        IEmoteCache emoteCache,
        IActiveEmoteTracker activeEmoteTracker,
        IConfigurationService configService,
        Func<DateTime>? utcNowProvider) {

        this.statisticsService = statisticsService;
        this.emoteCache = emoteCache;
        this.activeEmoteTracker = activeEmoteTracker;
        this.configService = configService;
        this.utcNowProvider = utcNowProvider ?? (() => DateTime.UtcNow);

        this.statisticsService.StatisticsChanged += this.Refresh;
        this.emoteCache.CacheUpdated += this.Refresh;
        this.configService.ProfileLoaded += this.Refresh;

        this.Refresh();
    }

    public void RefreshLiveDurationsIfActive() {
        if (this.activeEmoteTracker.CurrentEmote == null) return;

        DateTime nowUtc = this.utcNowProvider();
        if ((nowUtc - this.lastLiveRefreshUtc).TotalSeconds < 1.0) return;

        this.lastLiveRefreshUtc = nowUtc;
        this.Refresh();
    }

    public void Refresh() {
        string query = this.searchQuery.Trim();
        bool hasQuery = !string.IsNullOrEmpty(query);

        IEnumerable<EmoteUsageSummary> emotes = this.statisticsService.GetTopEmotes();
        if (hasQuery) {
            emotes = emotes.Where(e =>
                e.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                (!string.IsNullOrEmpty(e.Command) && e.Command.Contains(query, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrEmpty(e.ActiveModName) && e.ActiveModName.Contains(query, StringComparison.OrdinalIgnoreCase)));
        }

        emotes = this.sortMode switch {
            StatisticsSortMode.TotalDuration => emotes.OrderByDescending(e => e.TotalDuration).ThenByDescending(e => e.PlayCount),
            StatisticsSortMode.RecentlyUsed => emotes.OrderByDescending(e => e.LastUsedUtc).ThenByDescending(e => e.PlayCount),
            _ => emotes.OrderByDescending(e => e.PlayCount).ThenByDescending(e => e.TotalDuration)
        };

        this.filteredEmotes = emotes.ToList();

        IEnumerable<ModUsageSummary> mods = this.statisticsService.GetTopMods();
        if (hasQuery)
            mods = mods.Where(m => m.ModName.Contains(query, StringComparison.OrdinalIgnoreCase));

        mods = this.sortMode switch {
            StatisticsSortMode.TotalDuration => mods.OrderByDescending(m => m.TotalDuration).ThenByDescending(m => m.PlayCount),
            StatisticsSortMode.RecentlyUsed => mods.OrderByDescending(m => m.LastUsedUtc).ThenByDescending(m => m.PlayCount),
            _ => mods.OrderByDescending(m => m.PlayCount).ThenByDescending(m => m.TotalDuration)
        };

        this.filteredMods = mods.ToList();
    }

    public void ResetAllStatistics() {
        this.statisticsService.ResetCharacterStatistics();
    }

    public void Dispose() {
        if (this.isDisposed) return;
        this.isDisposed = true;

        this.statisticsService.StatisticsChanged -= this.Refresh;
        this.emoteCache.CacheUpdated -= this.Refresh;
        this.configService.ProfileLoaded -= this.Refresh;
    }
}