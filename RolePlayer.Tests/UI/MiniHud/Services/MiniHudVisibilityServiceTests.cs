namespace RolePlayer.Tests.UI.MiniHud.Services;

using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using NSubstitute;
using RolePlayer.Core.Configuration.Models;
using RolePlayer.UI.MiniHud.Services;
using Xunit;

public class MiniHudVisibilityServiceTests {
    [Fact]
    public void ShouldHide_RespectsLoginCutsceneCombatAndDutyFlags() {
        var condition = Substitute.For<ICondition>();
        var clientState = Substitute.For<IClientState>();
        var service = new MiniHudVisibilityService(condition, clientState);
        var config = new MiniHudConfig { HideInCombat = true, HideInDuty = false };

        clientState.IsLoggedIn.Returns(false);
        Assert.True(service.ShouldHide(config));

        clientState.IsLoggedIn.Returns(true);
        Assert.False(service.ShouldHide(config));

        condition[ConditionFlag.WatchingCutscene].Returns(true);
        Assert.True(service.ShouldHide(config));
        condition[ConditionFlag.WatchingCutscene].Returns(false);

        condition[ConditionFlag.InCombat].Returns(true);
        Assert.True(service.ShouldHide(config));
        config.HideInCombat = false;
        Assert.False(service.ShouldHide(config));

        condition[ConditionFlag.BoundByDuty].Returns(true);
        Assert.False(service.ShouldHide(config));
        config.HideInDuty = true;
        Assert.True(service.ShouldHide(config));
    }
}