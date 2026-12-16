namespace RolePlayer.Tests.Core.Emotes.Services;

using Dalamud.Plugin.Services;
using NSubstitute;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.Core.Emotes.Models;
using RolePlayer.Core.Emotes.Services;
using RolePlayer.Core.Logging.Contracts;
using System.Collections.Generic;
using System.Threading.Tasks;
using Xunit;

public class EmoteCacheServiceTests {
    [Fact]
    public async Task ForceRefresh_SnapshotsOnFrameworkThreadAndPublishesCompletedCacheOnMainThread() {
        var mockRepo = Substitute.For<IRawEmoteRepository>();
        var mockPlayerState = Substitute.For<IPlayerUnlockState>();
        var mockModState = Substitute.For<IEmoteModState>();
        var mockUnlockSource = Substitute.For<IUnlockSourceProvider>();
        var mockFramework = Substitute.For<IFramework>();
        var mockLogger = Substitute.For<ILoggerService>();

        mockPlayerState.IsPlayerValid.Returns(true);
        mockPlayerState.IsEmoteUnlocked(1).Returns(true);
        mockModState.GetModNameModifyingEmote(1).Returns("Custom Dance Pack");

        mockRepo.GetBaseEmotes().Returns(new List<EnrichedEmote> {
            new EnrichedEmote { Id = 1, Name = "Test Emote", IsUnlockable = true, UnlockLink = 10 }
        });

        bool eventFired = false;

        using var service = new EmoteCacheService(mockRepo, mockPlayerState, mockModState, mockUnlockSource, mockFramework, mockLogger);
        service.CacheUpdated += () => eventFired = true;

        // Tick 1: starts background mod resolution after snapshotting native state on framework thread
        mockFramework.Update += Raise.Event<IFramework.OnUpdateDelegate>(mockFramework);
        Assert.NotNull(service.CurrentRefreshTask);
        await service.CurrentRefreshTask!;

        // CacheUpdated must NOT fire off-thread before the next framework tick
        Assert.False(eventFired);

        // Tick 2: publishes the resolved cache on the main framework thread
        mockFramework.Update += Raise.Event<IFramework.OnUpdateDelegate>(mockFramework);

        Assert.True(service.IsReady);
        Assert.True(eventFired);
        Assert.Single(service.GetCachedEmotes());
        Assert.True(service.GetCachedEmotes()[0].IsModded);
        Assert.Equal("Custom Dance Pack", service.GetCachedEmotes()[0].ModName);
    }
}