namespace RolePlayer.Tests.Core.Statistics.Services;

using Dalamud.Plugin.Services;
using NSubstitute;
using RolePlayer.Core.Configuration.Contracts;
using RolePlayer.Core.Configuration.Models;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.Core.Emotes.Models;
using RolePlayer.Core.Statistics.Services;
using System;
using System.Collections.Generic;
using Xunit;

public class EmoteStatisticsServiceTests {
    [Fact]
    public void ActiveEmoteChanged_TracksEmotePlaysModPlaysLiveAndFinalizedDurationsWithoutDoubleCountingCacheRefreshes() {
        var activeTracker = Substitute.For<IActiveEmoteTracker>();
        var configService = Substitute.For<IConfigurationService>();
        var emoteCache = Substitute.For<IEmoteCache>();
        var fallbackProvider = Substitute.For<IEmoteFallbackProvider>();
        var framework = Substitute.For<IFramework>();

        var profile = new CharacterProfile();
        configService.GetCurrentProfile().Returns(profile);

        emoteCache.IsReady.Returns(true);
        emoteCache.GetCachedEmotes().Returns(new List<EnrichedEmote> {
            new EnrichedEmote { Id = 55, Name = "Dance", LocalizedCommand = "/dance", IsUnlocked = true, IsModded = true, ModName = "Club Pack" },
            new EnrichedEmote { Id = 16, Name = "Wave", LocalizedCommand = "/wave", IsUnlocked = true }
        });

        DateTime clock = new(2026, 12, 17, 20, 0, 0, DateTimeKind.Utc);

        using var service = new EmoteStatisticsService(
            activeTracker,
            configService,
            emoteCache,
            fallbackProvider,
            framework,
            () => clock);

        // Start /dance before Penumbra mod cache completes
        var startT0 = clock;
        activeTracker.ActiveEmoteChanged += Raise.Event<Action<ActiveEmoteSnapshot?>>(new ActiveEmoteSnapshot {
            EmoteId = 55,
            Name = "Dance",
            StartedAtUtc = startT0,
            IsModded = false
        });

        Assert.Equal(1, service.TotalEmoteExecutions);
        Assert.Equal(0, service.TotalModdedExecutions);

        // CacheUpdated refreshes the SAME activation with its Penumbra mod: credits mod once, does NOT double-count emote
        activeTracker.ActiveEmoteChanged += Raise.Event<Action<ActiveEmoteSnapshot?>>(new ActiveEmoteSnapshot {
            EmoteId = 55,
            Name = "Dance",
            StartedAtUtc = startT0,
            IsModded = true,
            ModName = "Club Pack"
        });

        Assert.Equal(1, service.TotalEmoteExecutions);
        Assert.Equal(1, service.TotalModdedExecutions);
        Assert.Equal(1, service.SessionEmoteExecutions);

        // Advance clock 30 seconds while still dancing -> live duration reflects 30s
        clock = clock.AddSeconds(30);
        var liveTop = service.GetTopEmotes();
        Assert.Single(liveTop);
        Assert.Equal(30.0, liveTop[0].TotalDuration.TotalSeconds, 1);

        // Switch directly to /wave for 10 seconds, then stop
        activeTracker.ActiveEmoteChanged += Raise.Event<Action<ActiveEmoteSnapshot?>>(new ActiveEmoteSnapshot {
            EmoteId = 16,
            Name = "Wave",
            StartedAtUtc = clock,
            IsModded = false
        });

        clock = clock.AddSeconds(10);
        activeTracker.ActiveEmoteChanged += Raise.Event<Action<ActiveEmoteSnapshot?>>((ActiveEmoteSnapshot?)null);

        Assert.Equal(2, service.TotalEmoteExecutions);
        Assert.Equal(1, service.TotalModdedExecutions);

        var topMods = service.GetTopMods();
        Assert.Single(topMods);
        Assert.Equal("Club Pack", topMods[0].ModName);
        Assert.Equal(1, topMods[0].PlayCount);
        Assert.Equal(30.0, topMods[0].TotalDuration.TotalSeconds, 1);

        // Debounced save flushes after 5+ seconds on framework tick
        clock = clock.AddSeconds(6);
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        configService.Received(1).Save();

        // Reset clears character and session counters
        service.ResetCharacterStatistics();
        Assert.Equal(0, service.TotalEmoteExecutions);
        Assert.Empty(service.GetTopEmotes());
        Assert.Empty(service.GetTopMods());
    }
}