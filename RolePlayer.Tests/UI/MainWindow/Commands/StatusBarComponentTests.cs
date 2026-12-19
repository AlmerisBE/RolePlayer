namespace RolePlayer.Tests.UI.MainWindow.Components;

using NSubstitute;
using RolePlayer.Core.Configuration.Contracts;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.Core.Emotes.Models;
using RolePlayer.UI.Localization.Contracts;
using RolePlayer.UI.MainWindow.Components;
using RolePlayer.UI.MainWindow.Contracts;
using System;
using System.Collections.Generic;
using Xunit;

public class StatusBarComponentTests {
    [Fact]
    public void UpdateStats_ComputesUnlockedAndTotalCountsOnCacheUpdated() {
        var execution = Substitute.For<IEmoteExecutionService>();
        var emoteCache = Substitute.For<IEmoteCache>();
        var contextService = Substitute.For<IContextManagementService>();
        var localization = Substitute.For<ILocalizationService>();
        var hudToggle = Substitute.For<IMiniHudToggle>();

        emoteCache.IsReady.Returns(true);
        emoteCache.GetCachedEmotes().Returns(new List<EnrichedEmote> {
            new EnrichedEmote { Id = 1, IsUnlocked = true },
            new EnrichedEmote { Id = 2, IsUnlocked = false },
            new EnrichedEmote { Id = 3, IsUnlocked = true }
        });

        using var statusBar = new StatusBarComponent(execution, emoteCache, contextService, localization, hudToggle);

        Assert.Equal(2, statusBar.UnlockedEmotesCount);
        Assert.Equal(3, statusBar.TotalEmotesCount);

        emoteCache.GetCachedEmotes().Returns(new List<EnrichedEmote> {
            new EnrichedEmote { Id = 1, IsUnlocked = true },
            new EnrichedEmote { Id = 2, IsUnlocked = true },
            new EnrichedEmote { Id = 3, IsUnlocked = true }
        });

        emoteCache.CacheUpdated += Raise.Event<Action>();

        Assert.Equal(3, statusBar.UnlockedEmotesCount);
        Assert.Equal(3, statusBar.TotalEmotesCount);
    }
}