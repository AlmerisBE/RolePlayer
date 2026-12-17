namespace RolePlayer.Tests.Core.Emotes.Services;

using Dalamud.Plugin.Services;
using NSubstitute;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.Core.Emotes.Models;
using RolePlayer.Core.Emotes.Services;
using System;
using System.Collections.Generic;
using Xunit;

public class ActiveEmoteTrackerServiceTests {
    private static IIdleEmoteClassifier CreateDefaultIdleClassifier() {
        var classifier = Substitute.For<IIdleEmoteClassifier>();
        classifier.IsIdleEmote(Arg.Is<uint>(id => id == 0 || id == 50 || id == 51 || id == 52 || id == 53 || id == 90 || id == 92)).Returns(true);
        return classifier;
    }

    [Fact]
    public void OnFrameworkUpdate_DetectsTransitionsFromCacheAndClearsOnStop() {
        var playerState = Substitute.For<IPlayerStateProvider>();
        var emoteCache = Substitute.For<IEmoteCache>();
        var fallbackProvider = Substitute.For<IEmoteFallbackProvider>();
        var modState = Substitute.For<IEmoteModState>();
        var idleClassifier = CreateDefaultIdleClassifier();
        var framework = Substitute.For<IFramework>();

        var startTime = new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);
        playerState.IsPlayerValid.Returns(true);
        emoteCache.IsReady.Returns(true);
        emoteCache.GetCachedEmotes().Returns(new List<EnrichedEmote> {
            new EnrichedEmote {
                Id = 55,
                Name = "Dance",
                IconId = 64001,
                LocalizedCommand = "/danser",
                EnglishCommand = "/dance",
                IsUnlocked = true,
                IsModded = true,
                ModName = "Tavern Jig Pack"
            }
        });

        using var tracker = new ActiveEmoteTrackerService(
            playerState,
            emoteCache,
            fallbackProvider,
            modState,
            idleClassifier,
            framework,
            () => startTime);

        var notifications = new List<ActiveEmoteSnapshot?>();
        tracker.ActiveEmoteChanged += s => notifications.Add(s);

        playerState.GetActiveEmoteId().Returns(0u);
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        Assert.Null(tracker.CurrentEmote);
        Assert.Empty(notifications);

        playerState.GetActiveEmoteId().Returns(55u);
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        Assert.NotNull(tracker.CurrentEmote);
        Assert.Equal("Dance", tracker.CurrentEmote!.Name);
        Assert.True(tracker.CurrentEmote.IsModded);
        Assert.Equal("Tavern Jig Pack", tracker.CurrentEmote.ModName);
        Assert.Equal(startTime, tracker.CurrentEmote.StartedAtUtc);
        Assert.Single(notifications);
        fallbackProvider.DidNotReceiveWithAnyArgs().ResolveEmote(default);

        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        Assert.Single(notifications);

        playerState.GetActiveEmoteId().Returns(0u);
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        Assert.Null(tracker.CurrentEmote);
        Assert.Equal(2, notifications.Count);
        Assert.Null(notifications[1]);
    }

    [Fact]
    public void OnFrameworkUpdate_IgnoresStandingAndSittingIdlesAndClearsActiveEmoteWhenReturningToSeatedIdle() {
        var playerState = Substitute.For<IPlayerStateProvider>();
        var emoteCache = Substitute.For<IEmoteCache>();
        var fallbackProvider = Substitute.For<IEmoteFallbackProvider>();
        var modState = Substitute.For<IEmoteModState>();
        var idleClassifier = CreateDefaultIdleClassifier();
        var framework = Substitute.For<IFramework>();

        playerState.IsPlayerValid.Returns(true);
        emoteCache.IsReady.Returns(true);
        emoteCache.GetCachedEmotes().Returns(new List<EnrichedEmote> {
            new EnrichedEmote { Id = 50, Name = "Sit", LocalizedCommand = "/sit", IsUnlocked = true },
            new EnrichedEmote { Id = 16, Name = "Wave", LocalizedCommand = "/wave", IsUnlocked = true }
        });

        using var tracker = new ActiveEmoteTrackerService(
            playerState,
            emoteCache,
            fallbackProvider,
            modState,
            idleClassifier,
            framework);

        var notifications = new List<ActiveEmoteSnapshot?>();
        tracker.ActiveEmoteChanged += s => notifications.Add(s);

        // Standing /cpose idle (92) and sitting (/sit 50, /groundsit 52) must never emit active emote snapshots
        playerState.GetActiveEmoteId().Returns(92u);
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        playerState.GetActiveEmoteId().Returns(50u);
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        playerState.GetActiveEmoteId().Returns(52u);
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);

        Assert.Null(tracker.CurrentEmote);
        Assert.Empty(notifications);

        // Performing /wave (16) while seated on chair (50) tracks /wave, then returning to 50 clears CurrentEmote cleanly
        playerState.GetActiveEmoteId().Returns(16u);
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        Assert.NotNull(tracker.CurrentEmote);
        Assert.Equal(16u, tracker.CurrentEmote!.EmoteId);
        Assert.Single(notifications);

        playerState.GetActiveEmoteId().Returns(50u);
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        Assert.Null(tracker.CurrentEmote);
        Assert.Equal(2, notifications.Count);
        Assert.Null(notifications[1]);
    }

    [Fact]
    public void OnCacheUpdated_RefreshesActiveModMetadataWhilePreservingStartTimestamp() {
        var playerState = Substitute.For<IPlayerStateProvider>();
        var emoteCache = Substitute.For<IEmoteCache>();
        var fallbackProvider = Substitute.For<IEmoteFallbackProvider>();
        var modState = Substitute.For<IEmoteModState>();
        var idleClassifier = CreateDefaultIdleClassifier();
        var framework = Substitute.For<IFramework>();

        DateTime currentClock = new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);
        playerState.IsPlayerValid.Returns(true);
        playerState.GetActiveEmoteId().Returns(174u);

        var cachedList = new List<EnrichedEmote> {
            new EnrichedEmote { Id = 174, Name = "Lean", IsModded = false, ModName = string.Empty, HasVariations = true }
        };
        emoteCache.IsReady.Returns(true);
        emoteCache.GetCachedEmotes().Returns(_ => cachedList);

        using var tracker = new ActiveEmoteTrackerService(
            playerState,
            emoteCache,
            fallbackProvider,
            modState,
            idleClassifier,
            framework,
            () => currentClock);

        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        var originalStart = tracker.CurrentEmote!.StartedAtUtc;
        Assert.False(tracker.CurrentEmote.IsModded);

        currentClock = currentClock.AddSeconds(45);
        cachedList = new List<EnrichedEmote> {
            new EnrichedEmote { Id = 174, Name = "Lean", IsModded = true, ModName = "Wall Lean Pose", HasVariations = true }
        };

        emoteCache.CacheUpdated += Raise.Event<Action>();

        Assert.NotNull(tracker.CurrentEmote);
        Assert.True(tracker.CurrentEmote!.IsModded);
        Assert.Equal("Wall Lean Pose", tracker.CurrentEmote.ModName);
        Assert.Equal(originalStart, tracker.CurrentEmote.StartedAtUtc);
    }

    [Fact]
    public void OnFrameworkUpdate_UsesFallbackOnceForNonIdleVariantAndClearsWhenPlayerInvalid() {
        var playerState = Substitute.For<IPlayerStateProvider>();
        var emoteCache = Substitute.For<IEmoteCache>();
        var fallbackProvider = Substitute.For<IEmoteFallbackProvider>();
        var modState = Substitute.For<IEmoteModState>();
        var idleClassifier = CreateDefaultIdleClassifier();
        var framework = Substitute.For<IFramework>();

        playerState.IsPlayerValid.Returns(true);
        emoteCache.IsReady.Returns(true);
        emoteCache.GetCachedEmotes().Returns(new List<EnrichedEmote>());

        fallbackProvider.ResolveEmote(113u).Returns(new EnrichedEmote {
            Id = 113,
            Name = "Hug"
        });
        modState.GetModNameModifyingEmote(113u).Returns("Warm Hug Mod");

        using var tracker = new ActiveEmoteTrackerService(
            playerState,
            emoteCache,
            fallbackProvider,
            modState,
            idleClassifier,
            framework);

        playerState.GetActiveEmoteId().Returns(113u);
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);

        Assert.NotNull(tracker.CurrentEmote);
        Assert.Equal("Hug", tracker.CurrentEmote!.Name);
        Assert.Equal("Warm Hug Mod", tracker.CurrentEmote.ModName);
        fallbackProvider.Received(1).ResolveEmote(113u);

        playerState.IsPlayerValid.Returns(false);
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        Assert.Null(tracker.CurrentEmote);

        playerState.IsPlayerValid.Returns(true);
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        Assert.NotNull(tracker.CurrentEmote);
        fallbackProvider.Received(1).ResolveEmote(113u);
        modState.Received(1).GetModNameModifyingEmote(113u);
    }
}