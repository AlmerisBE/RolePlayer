namespace RolePlayer.Tests.Core.Emotes.Services;

using Dalamud.Plugin.Services;
using NSubstitute;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.Core.Emotes.Models;
using RolePlayer.Core.Emotes.Services;
using RolePlayer.Core.Logging.Contracts;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

public class EmoteCacheServiceStabilityTests {
    [Fact]
    public async Task ForceRefresh_AbortsSupersededGenerationWithoutPublishingStaleModSnapshot() {
        var repo = Substitute.For<IRawEmoteRepository>();
        var playerState = Substitute.For<IPlayerUnlockState>();
        var modState = Substitute.For<IEmoteModState>();
        var unlockProvider = Substitute.For<IUnlockSourceProvider>();
        var framework = Substitute.For<IFramework>();
        var logger = Substitute.For<ILoggerService>();

        playerState.IsPlayerValid.Returns(true);
        repo.GetBaseEmotes().Returns(_ => new List<EnrichedEmote> {
            new EnrichedEmote { Id = 1, Name = "Wave" },
            new EnrichedEmote { Id = 2, Name = "Dance" }
        });

        using var firstEmoteEntered = new ManualResetEventSlim(false);
        using var allowFirstPassContinue = new ManualResetEventSlim(false);
        string currentModLabel = "StaleMod";
        int firstPassCalls = 0;

        modState.GetModNameModifyingEmote(Arg.Any<uint>()).Returns(ci => {
            if (currentModLabel == "StaleMod") {
                int count = Interlocked.Increment(ref firstPassCalls);
                if (count == 1) {
                    firstEmoteEntered.Set();
                    allowFirstPassContinue.Wait(2000);
                }
            }
            return currentModLabel;
        });

        using var service = new EmoteCacheService(repo, playerState, modState, unlockProvider, framework, logger);

        int cacheUpdatedCount = 0;
        service.CacheUpdated += () => cacheUpdatedCount++;

        // Start Generation 1 background pass
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        Assert.True(firstEmoteEntered.Wait(2000));

        // Trigger Generation 2 while Generation 1 is mid-flight
        currentModLabel = "FreshMod";
        service.ForceRefresh();
        allowFirstPassContinue.Set();

        await service.CurrentRefreshTask!;

        // Generation 1 was superseded -> must NOT publish stale snapshot or fire CacheUpdated
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        Assert.Equal(0, cacheUpdatedCount);
        Assert.Equal(1, firstPassCalls);

        // Generation 2 just launched on that framework tick; await and publish it
        await service.CurrentRefreshTask!;
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);

        Assert.Equal(1, cacheUpdatedCount);
        Assert.True(service.IsReady);
        Assert.All(service.GetCachedEmotes(), e => Assert.Equal("FreshMod", e.ModName));
    }
}