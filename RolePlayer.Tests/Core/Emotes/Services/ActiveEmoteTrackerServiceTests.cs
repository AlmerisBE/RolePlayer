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
    [Fact]
    public void OnFrameworkUpdate_DetectsTransitionsFromCacheAndClearsOnStop() {
        var playerState = Substitute.For<IPlayerStateProvider>();
        var emoteCache = Substitute.For<IEmoteCache>();
        var fallbackProvider = Substitute.For<IEmoteFallbackProvider>();
        var modState = Substitute.For<IEmoteModState>();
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
            framework,
            () => startTime);

        var notifications = new List<ActiveEmoteSnapshot?>();
        tracker.ActiveEmoteChanged += s => notifications.Add(s);

        // Idle tick: no event fired
        playerState.GetActiveEmoteId().Returns(0u);
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        Assert.Null(tracker.CurrentEmote);
        Assert.Empty(notifications);

        // Start emote 55: resolved from cache without fallback IPC
        playerState.GetActiveEmoteId().Returns(55u);
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        Assert.NotNull(tracker.CurrentEmote);
        Assert.Equal("Dance", tracker.CurrentEmote!.Name);
        Assert.True(tracker.CurrentEmote.IsModded);
        Assert.Equal("Tavern Jig Pack", tracker.CurrentEmote.ModName);
        Assert.Equal(startTime, tracker.CurrentEmote.StartedAtUtc);
        Assert.Single(notifications);
        fallbackProvider.DidNotReceiveWithAnyArgs().ResolveEmote(default);

        // Subsequent tick on same emote: zero duplicate notifications
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        Assert.Single(notifications);

        // Stop emote (0): clears snapshot and notifies null
        playerState.GetActiveEmoteId().Returns(0u);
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
        var framework = Substitute.For<IFramework>();

        DateTime currentClock = new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);
        playerState.IsPlayerValid.Returns(true);
        playerState.GetActiveEmoteId().Returns(52u);

        var cachedList = new List<EnrichedEmote> {
            new EnrichedEmote { Id = 52, Name = "Ground Sit", IsModded = false, ModName = string.Empty, HasVariations = true }
        };
        emoteCache.IsReady.Returns(true);
        emoteCache.GetCachedEmotes().Returns(_ => cachedList);

        using var tracker = new ActiveEmoteTrackerService(
            playerState,
            emoteCache,
            fallbackProvider,
            modState,
            framework,
            () => currentClock);

        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        var originalStart = tracker.CurrentEmote!.StartedAtUtc;
        Assert.False(tracker.CurrentEmote.IsModded);

        // Advance clock and simulate Penumbra mod activation mid-emote
        currentClock = currentClock.AddSeconds(45);
        cachedList = new List<EnrichedEmote> {
            new EnrichedEmote { Id = 52, Name = "Ground Sit", IsModded = true, ModName = "Cozy Sit Pose", HasVariations = true }
        };

        emoteCache.CacheUpdated += Raise.Event<Action>();

        Assert.NotNull(tracker.CurrentEmote);
        Assert.True(tracker.CurrentEmote!.IsModded);
        Assert.Equal("Cozy Sit Pose", tracker.CurrentEmote.ModName);
        Assert.Equal(originalStart, tracker.CurrentEmote.StartedAtUtc);
    }

    [Fact]
    public void OnFrameworkUpdate_UsesFallbackOnceForCommandlessEmoteAndClearsWhenPlayerInvalid() {
        var playerState = Substitute.For<IPlayerStateProvider>();
        var emoteCache = Substitute.For<IEmoteCache>();
        var fallbackProvider = Substitute.For<IEmoteFallbackProvider>();
        var modState = Substitute.For<IEmoteModState>();
        var framework = Substitute.For<IFramework>();

        playerState.IsPlayerValid.Returns(true);
        emoteCache.IsReady.Returns(true);
        emoteCache.GetCachedEmotes().Returns(new List<EnrichedEmote>());

        fallbackProvider.ResolveEmote(50u).Returns(new EnrichedEmote {
            Id = 50,
            Name = "Sit",
            HasVariations = true
        });
        modState.GetModNameModifyingEmote(50u).Returns("Chair Lounge Mod");

        using var tracker = new ActiveEmoteTrackerService(playerState, emoteCache, fallbackProvider, modState, framework);

        playerState.GetActiveEmoteId().Returns(50u);
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);

        Assert.NotNull(tracker.CurrentEmote);
        Assert.Equal("Sit", tracker.CurrentEmote!.Name);
        Assert.Equal("Chair Lounge Mod", tracker.CurrentEmote.ModName);
        fallbackProvider.Received(1).ResolveEmote(50u);

        // Zone transition invalidates player -> clears active emote
        playerState.IsPlayerValid.Returns(false);
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        Assert.Null(tracker.CurrentEmote);

        // Re-entering emote 50 uses cached fallback without repeating IPC resolution
        playerState.IsPlayerValid.Returns(true);
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        Assert.NotNull(tracker.CurrentEmote);
        fallbackProvider.Received(1).ResolveEmote(50u);
        modState.Received(1).GetModNameModifyingEmote(50u);
    }
}