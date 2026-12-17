namespace RolePlayer.Tests.Core.Emotes.Services;

using Dalamud.Plugin.Services;
using NSubstitute;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.Core.Emotes.Models;
using RolePlayer.Core.Emotes.Services;
using System;
using System.Collections.Generic;
using Xunit;

public class TargetEmoteTrackerServiceTests {
    private static IIdleEmoteClassifier CreateDefaultIdleClassifier() {
        var classifier = Substitute.For<IIdleEmoteClassifier>();
        classifier.IsIdleEmote(Arg.Is<uint>(id => id == 0 || id == 50 || id == 52 || id == 90 || id == 92)).Returns(true);
        return classifier;
    }

    [Fact]
    public void OnFrameworkUpdate_ResolvesTargetNameOnlyOnTargetSwitchTreatsSittingAsIdleAndExposesPureVanillaMetadata() {
        var playerState = Substitute.For<IPlayerStateProvider>();
        var targetState = Substitute.For<ITargetStateProvider>();
        var emoteCache = Substitute.For<IEmoteCache>();
        var fallbackProvider = Substitute.For<IEmoteFallbackProvider>();
        var idleClassifier = CreateDefaultIdleClassifier();
        var framework = Substitute.For<IFramework>();

        var now = new DateTime(2026, 12, 17, 1, 0, 0, DateTimeKind.Utc);
        playerState.IsPlayerValid.Returns(true);
        emoteCache.IsReady.Returns(true);
        emoteCache.GetCachedEmotes().Returns(new List<EnrichedEmote> {
            new EnrichedEmote {
                Id = 101,
                Name = "Bee's Knees",
                IconId = 64050,
                LocalizedCommand = "/beesknees",
                IsUnlockable = true,
                IsUnlocked = false,
                UnlockRequirement = "Gold Saucer (MGP)",
                IsModded = true,
                ModName = "LocalOnlyMod"
            }
        });

        // Target starts seated on a chair (EmoteId = 50), which must be treated as idle (HasActiveEmote == false)
        RawTargetState currentRaw = new(500UL, 50u, true);
        bool hasTarget = true;
        targetState.TryGetTargetState(out Arg.Any<RawTargetState>())
            .Returns(ci => {
                ci[0] = currentRaw;
                return hasTarget;
            });
        targetState.ResolveCurrentTargetName().Returns("Partner@Moogle");

        using var tracker = new TargetEmoteTrackerService(
            playerState,
            targetState,
            emoteCache,
            fallbackProvider,
            idleClassifier,
            framework,
            () => now);

        var events = new List<TargetEmoteSnapshot?>();
        tracker.TargetEmoteChanged += s => events.Add(s);

        // Tick 1: target selected while sitting idle (50) -> resolves name once, reports HasActiveEmote == false
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        Assert.Single(events);
        Assert.NotNull(tracker.CurrentTarget);
        Assert.False(tracker.CurrentTarget!.HasActiveEmote);
        Assert.Equal("Partner@Moogle", tracker.CurrentTarget.TargetName);
        targetState.Received(1).ResolveCurrentTargetName();

        // Tick 2: target cycles sitting pose (90 -> 52) -> stays idle without firing extra events
        currentRaw = new RawTargetState(500UL, 52u, true);
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        Assert.Single(events);

        // Tick 3: target performs emote 101 -> reuses cached target name and exposes vanilla metadata
        currentRaw = new RawTargetState(500UL, 101u, true);
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        Assert.Equal(2, events.Count);
        Assert.True(tracker.CurrentTarget.HasActiveEmote);
        Assert.Equal("Bee's Knees", tracker.CurrentTarget.EmoteName);
        Assert.False(tracker.CurrentTarget.IsUnlockedForLocalPlayer);
        Assert.Equal("Gold Saucer (MGP)", tracker.CurrentTarget.UnlockRequirement);
        targetState.Received(1).ResolveCurrentTargetName();

        // Tick 4: target cleared -> notifies null
        hasTarget = false;
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        Assert.Null(tracker.CurrentTarget);
        Assert.Equal(3, events.Count);
        Assert.Null(events[2]);
    }
}