namespace RolePlayer.Tests.UI.Statistics.Presenters;

using NSubstitute;
using RolePlayer.Core.Configuration.Contracts;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.Core.Statistics.Contracts;
using RolePlayer.Core.Statistics.Models;
using RolePlayer.UI.Statistics.Models;
using RolePlayer.UI.Statistics.Presenters;
using System;
using System.Collections.Generic;
using Xunit;

public class StatisticsPresenterTests {
    [Fact]
    public void SearchAndSort_FiltersAndOrdersEmotesAndModsDeterministically() {
        var statsService = Substitute.For<IEmoteStatisticsService>();
        var emoteCache = Substitute.For<IEmoteCache>();
        var activeTracker = Substitute.For<IActiveEmoteTracker>();
        var configService = Substitute.For<IConfigurationService>();

        var baseTime = new DateTime(2026, 12, 17, 18, 0, 0, DateTimeKind.Utc);
        statsService.GetTopEmotes().Returns(new List<EmoteUsageSummary> {
            new EmoteUsageSummary { EmoteId = 1, Name = "Wave", Command = "/wave", PlayCount = 10, TotalDuration = TimeSpan.FromSeconds(20), LastUsedUtc = baseTime },
            new EmoteUsageSummary { EmoteId = 2, Name = "Sit", Command = "/sit", ActiveModName = "Cozy Lounge", PlayCount = 3, TotalDuration = TimeSpan.FromMinutes(45), LastUsedUtc = baseTime.AddMinutes(10) }
        });

        statsService.GetTopMods().Returns(new List<ModUsageSummary> {
            new ModUsageSummary { ModName = "Cozy Lounge", PlayCount = 3, TotalDuration = TimeSpan.FromMinutes(45) },
            new ModUsageSummary { ModName = "Club Dance", PlayCount = 8, TotalDuration = TimeSpan.FromMinutes(5) }
        });

        using var presenter = new StatisticsPresenter(statsService, emoteCache, activeTracker, configService);

        // Default sort: PlayCount descending
        Assert.Equal("Wave", presenter.FilteredEmotes[0].Name);
        Assert.Equal("Club Dance", presenter.FilteredMods[0].ModName);

        // Sort by TotalDuration descending
        presenter.SortMode = StatisticsSortMode.TotalDuration;
        Assert.Equal("Sit", presenter.FilteredEmotes[0].Name);
        Assert.Equal("Cozy Lounge", presenter.FilteredMods[0].ModName);

        // Search query filters both emotes (matching ActiveModName) and mods
        presenter.SearchQuery = "cozy";
        Assert.Single(presenter.FilteredEmotes);
        Assert.Equal(2u, presenter.FilteredEmotes[0].EmoteId);
        Assert.Single(presenter.FilteredMods);
        Assert.Equal("Cozy Lounge", presenter.FilteredMods[0].ModName);
    }
}