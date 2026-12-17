namespace RolePlayer.Tests.Core.Statistics.Services;

using Dalamud.Plugin.Services;
using NSubstitute;
using RolePlayer.Core.Configuration.Contracts;
using RolePlayer.Core.Configuration.Models;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.Core.Emotes.Models;
using RolePlayer.Core.Statistics.Models;
using RolePlayer.Core.Statistics.Services;
using System;
using System.Collections.Generic;
using Xunit;

public class EmoteStatisticsServiceTests {
    private static IIdleEmoteClassifier CreateDefaultIdleClassifier() {
        var classifier = Substitute.For<IIdleEmoteClassifier>();
        classifier.IsIdleEmote(Arg.Is<uint>(id => id == 0 || id == 50 || id == 52 || id == 90 || id == 92)).Returns(true);
        return classifier;
    }

    [Fact]
    public void ActiveEmoteChanged_TracksEmotePlaysModPlaysLiveAndFinalizedDurationsWithoutDoubleCountingCacheRefreshes() {
        var activeTracker = Substitute.For<IActiveEmoteTracker>();
        var configService = Substitute.For<IConfigurationService>();
        var emoteCache = Substitute.For<IEmoteCache>();
        var fallbackProvider = Substitute.For<IEmoteFallbackProvider>();
        var idleClassifier = CreateDefaultIdleClassifier();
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
            idleClassifier,
            framework,
            () => clock);

        var startT0 = clock;
        activeTracker.ActiveEmoteChanged += Raise.Event<Action<ActiveEmoteSnapshot?>>(new ActiveEmoteSnapshot {
            EmoteId = 55,
            Name = "Dance",
            StartedAtUtc = startT0,
            IsModded = false
        });

        Assert.Equal(1, service.TotalEmoteExecutions);
        Assert.Equal(0, service.TotalModdedExecutions);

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

        clock = clock.AddSeconds(30);
        var liveTop = service.GetTopEmotes();
        Assert.Single(liveTop);
        Assert.Equal(30.0, liveTop[0].TotalDuration.TotalSeconds, 1);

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

        clock = clock.AddSeconds(6);
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        configService.Received(1).Save();

        service.ResetCharacterStatistics();
        Assert.Equal(0, service.TotalEmoteExecutions);
        Assert.Empty(service.GetTopEmotes());
        Assert.Empty(service.GetTopMods());
    }

    [Fact]
    public void Initialization_PurgesPersistedStandingAndSittingIdleEntriesAndRejectsFutureIdleSnapshots() {
        var activeTracker = Substitute.For<IActiveEmoteTracker>();
        var configService = Substitute.For<IConfigurationService>();
        var emoteCache = Substitute.For<IEmoteCache>();
        var fallbackProvider = Substitute.For<IEmoteFallbackProvider>();
        var idleClassifier = CreateDefaultIdleClassifier();
        var framework = Substitute.For<IFramework>();

        var profile = new CharacterProfile();
        profile.Statistics.TotalEmotePlays = 25;
        profile.Statistics.TotalModdedPlays = 18;
        profile.Statistics.Emotes[50] = new EmoteStatEntry { EmoteId = 50, PlayCount = 12, TotalDurationSeconds = 900 };
        profile.Statistics.Emotes[92] = new EmoteStatEntry { EmoteId = 92, PlayCount = 8, TotalDurationSeconds = 600 };
        profile.Statistics.Emotes[55] = new EmoteStatEntry { EmoteId = 55, PlayCount = 5, TotalDurationSeconds = 120 };

        profile.Statistics.Mods["Chair Idle Mod"] = new ModStatEntry {
            ModName = "Chair Idle Mod",
            PlayCount = 12,
            UsedEmoteIds = new HashSet<uint> { 50 }
        };
        profile.Statistics.Mods["Dance & Sit Pack"] = new ModStatEntry {
            ModName = "Dance & Sit Pack",
            PlayCount = 6,
            UsedEmoteIds = new HashSet<uint> { 50, 55 }
        };

        configService.GetCurrentProfile().Returns(profile);
        emoteCache.IsReady.Returns(true);
        emoteCache.GetCachedEmotes().Returns(new List<EnrichedEmote> {
            new EnrichedEmote { Id = 55, Name = "Dance", LocalizedCommand = "/dance", IsUnlocked = true }
        });

        using var service = new EmoteStatisticsService(
            activeTracker,
            configService,
            emoteCache,
            fallbackProvider,
            idleClassifier,
            framework);

        // Persisted standing/sitting idles (50, 92) and idle-only Penumbra mods are purged while Dance (55) is preserved
        Assert.Equal(5, service.TotalEmoteExecutions);
        Assert.Equal(5, service.TotalModdedExecutions);
        Assert.Equal(0, service.GetEmotePlayCount(50));
        Assert.Equal(5, service.GetEmotePlayCount(55));

        var topEmotes = service.GetTopEmotes();
        Assert.Single(topEmotes);
        Assert.Equal(55u, topEmotes[0].EmoteId);

        var topMods = service.GetTopMods();
        Assert.Single(topMods);
        Assert.Equal("Dance & Sit Pack", topMods[0].ModName);
        Assert.Equal(1, topMods[0].DistinctEmotesCount);

        // Sending an idle snapshot directly to StatisticsService must never increment counters
        activeTracker.ActiveEmoteChanged += Raise.Event<Action<ActiveEmoteSnapshot?>>(new ActiveEmoteSnapshot {
            EmoteId = 50,
            Name = "Sit",
            StartedAtUtc = DateTime.UtcNow
        });

        Assert.Equal(5, service.TotalEmoteExecutions);
        Assert.Equal(0, service.SessionEmoteExecutions);
    }
}