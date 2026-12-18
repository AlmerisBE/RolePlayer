namespace RolePlayer.Tests.Core.DeathRoll.Services;

using Dalamud.Plugin.Services;
using NSubstitute;
using RolePlayer.Core.Configuration.Contracts;
using RolePlayer.Core.Configuration.Models;
using RolePlayer.Core.DeathRoll.Contracts;
using RolePlayer.Core.DeathRoll.Models;
using RolePlayer.Core.DeathRoll.Services;
using RolePlayer.Core.Emotes.Contracts;
using System;
using Xunit;

public class DeathRollServiceTests {
    private DeathRollService CreateService(
        out IDiceRollFeed feed,
        out IDiceCommandExecutor executor,
        out ITargetStateProvider targetProvider,
        out IFramework framework,
        Func<DateTime>? clock = null) {

        feed = Substitute.For<IDiceRollFeed>();
        executor = Substitute.For<IDiceCommandExecutor>();
        targetProvider = Substitute.For<ITargetStateProvider>();
        framework = Substitute.For<IFramework>();

        var configService = Substitute.For<IConfigurationService>();
        configService.GetConfig().Returns(new PluginConfiguration {
            MiniHud = new MiniHudConfig {
                DeathRollDefaultMax = 999,
                DeathRollTimeoutMinutes = 5
            }
        });

        return new DeathRollService(feed, executor, configService, targetProvider, framework, clock);
    }

    [Fact]
    public void DiceRolled_TracksChainProgressionIgnoresUnrelatedBystandersAndDetectsGameOver() {
        using var service = this.CreateService(out var feed, out var executor, out var targetProvider, out _);
        targetProvider.ResolveCurrentTargetName().Returns(string.Empty);

        // Idle RollNext starts a fresh Death Roll with DefaultMaxRoll (999)
        service.RollNext();
        executor.Received(1).ExecuteRandom(999);
        executor.ClearReceivedCalls();

        // Turn 1: Opponent initiates with 542 out of 999
        feed.DiceRolled += Raise.Event<Action<DiceRollObservation>>(new DiceRollObservation("Ysaline", false, 542, 999));
        Assert.NotNull(service.CurrentState);
        Assert.Equal(542, service.CurrentState!.NextRollLimit);
        Assert.Equal(1, service.CurrentState.TurnCount);
        Assert.False(service.CurrentState.IsGameOver);

        // Local player clicks RollNext -> executes /random 542
        service.RollNext();
        executor.Received(1).ExecuteRandom(542);
        executor.ClearReceivedCalls();

        // Turn 2: Local player rolls 180 out of 542
        feed.DiceRolled += Raise.Event<Action<DiceRollObservation>>(new DiceRollObservation("Local Hero", true, 180, 542));
        Assert.Equal(180, service.CurrentState!.NextRollLimit);
        Assert.Equal(2, service.CurrentState.TurnCount);
        Assert.True(service.CurrentState.IsLastRollerLocalPlayer);
        Assert.True(service.CurrentState.LocalPlayerParticipated);

        // Unrelated untargeted bystander rolls 77 out of 100 -> must NOT hijack active chain
        feed.DiceRolled += Raise.Event<Action<DiceRollObservation>>(new DiceRollObservation("Random Bystander", false, 77, 100));
        Assert.Equal(180, service.CurrentState!.NextRollLimit);
        Assert.Equal(2, service.CurrentState.TurnCount);

        // Turn 3: Opponent replies out of 180 and rolls a 1 -> Game Over!
        feed.DiceRolled += Raise.Event<Action<DiceRollObservation>>(new DiceRollObservation("Ysaline", false, 1, 180));
        Assert.True(service.CurrentState!.IsGameOver);
        Assert.Equal("Ysaline", service.CurrentState.LastRollerName);
        Assert.Equal(3, service.CurrentState.TurnCount);

        // RollNext after Game Over starts a brand-new 999 roll
        service.RollNext();
        executor.Received(1).ExecuteRandom(999);
    }

    [Fact]
    public void DiceRolled_AllowsTargetedOpponentToRestartChainWithNewMax() {
        using var service = this.CreateService(out var feed, out _, out var targetProvider, out _);
        targetProvider.ResolveCurrentTargetName().Returns("Dou King@Phoenix");

        feed.DiceRolled += Raise.Event<Action<DiceRollObservation>>(new DiceRollObservation("Local Hero", true, 320, 999));
        Assert.Equal(320, service.CurrentState!.NextRollLimit);

        // Targeted opponent (even without @Phoenix suffix in local chat) starts a new /random 999
        feed.DiceRolled += Raise.Event<Action<DiceRollObservation>>(new DiceRollObservation("Dou King", false, 777, 999));
        Assert.Equal(777, service.CurrentState!.NextRollLimit);
        Assert.Equal(1, service.CurrentState.TurnCount);
    }

    [Fact]
    public void OnFrameworkUpdate_AutoResetsExpiredChainAfterConfiguredTimeout() {
        DateTime now = new(2026, 12, 17, 1, 0, 0, DateTimeKind.Utc);
        using var service = this.CreateService(out var feed, out _, out _, out var framework, () => now);

        feed.DiceRolled += Raise.Event<Action<DiceRollObservation>>(new DiceRollObservation("Ysaline", false, 450, 999));
        Assert.NotNull(service.CurrentState);

        now = now.AddMinutes(6);
        for (int i = 0; i < 60; i++)
            framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);

        Assert.Null(service.CurrentState);
    }

    [Fact]
    public void ProfileLoaded_ResetsActiveDeathRollSessionOnCharacterLogin() {
        var feed = Substitute.For<IDiceRollFeed>();
        var executor = Substitute.For<IDiceCommandExecutor>();
        var targetProvider = Substitute.For<ITargetStateProvider>();
        var framework = Substitute.For<IFramework>();
        var configService = Substitute.For<IConfigurationService>();
        configService.GetConfig().Returns(new PluginConfiguration());

        using var service = new DeathRollService(feed, executor, configService, targetProvider, framework);

        feed.DiceRolled += Raise.Event<Action<DiceRollObservation>>(new DiceRollObservation("Ysaline", false, 542, 999));
        Assert.NotNull(service.CurrentState);

        // Character login / profile switch clears stale Death Roll state
        configService.ProfileLoaded += Raise.Event<Action>();
        Assert.Null(service.CurrentState);
    }
}