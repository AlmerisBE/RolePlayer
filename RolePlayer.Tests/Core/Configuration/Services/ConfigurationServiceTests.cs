namespace RolePlayer.Tests.Core.Configuration.Services;

using Dalamud.Configuration;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using NSubstitute;
using RolePlayer.Core.Configuration.Models;
using RolePlayer.Core.Configuration.Services;
using Xunit;

public class ConfigurationServiceTests {
    [Fact]
    public void ConfigurationService_Initialization_LoadsExistingConfig() {
        var mockPluginInterface = Substitute.For<IDalamudPluginInterface>();
        var mockObjectTable = Substitute.For<IObjectTable>();
        var mockFramework = Substitute.For<IFramework>();
        var mockCondition = Substitute.For<ICondition>();

        var existingConfig = new PluginConfiguration { Version = 1 };
        mockPluginInterface.GetPluginConfig().Returns(existingConfig);

        using var service = new ConfigurationService(mockPluginInterface, mockObjectTable, mockFramework, mockCondition);
        var config = service.GetConfig();

        Assert.NotNull(config);
        Assert.Equal(1, config.Version);
    }

    [Fact]
    public void ConfigurationService_Initialization_CreatesNewConfigIfNull() {
        var mockPluginInterface = Substitute.For<IDalamudPluginInterface>();
        var mockObjectTable = Substitute.For<IObjectTable>();
        var mockFramework = Substitute.For<IFramework>();
        var mockCondition = Substitute.For<ICondition>();
        mockPluginInterface.GetPluginConfig().Returns((IPluginConfiguration)null!);

        using var service = new ConfigurationService(mockPluginInterface, mockObjectTable, mockFramework, mockCondition);
        var config = service.GetConfig();

        Assert.NotNull(config);
        Assert.Equal(1, config.Version);
    }

    [Fact]
    public void ConfigurationService_Save_PassesConfigToDalamud() {
        var mockPluginInterface = Substitute.For<IDalamudPluginInterface>();
        var mockObjectTable = Substitute.For<IObjectTable>();
        var mockFramework = Substitute.For<IFramework>();
        var mockCondition = Substitute.For<ICondition>();

        using var service = new ConfigurationService(mockPluginInterface, mockObjectTable, mockFramework, mockCondition);
        var config = service.GetConfig();

        config.Version = 2;
        service.Save();

        mockPluginInterface.Received(1).SavePluginConfig(config);
    }

    [Fact]
    public void OnFrameworkUpdate_ShortCircuitsUnchangedPlayerAndHandlesLogoutCleanly() {
        var mockPluginInterface = Substitute.For<IDalamudPluginInterface>();
        var mockObjectTable = Substitute.For<IObjectTable>();
        var mockFramework = Substitute.For<IFramework>();
        var mockCondition = Substitute.For<ICondition>();

        var mockPlayer = Substitute.For<IPlayerCharacter>();
        mockPlayer.Address.Returns(0x1000);
        mockPlayer.GameObjectId.Returns(42UL);
        mockPlayer.Name.Returns(new SeString(new TextPayload("Ysaline")));
        mockObjectTable.LocalPlayer.Returns(mockPlayer);

        using var service = new ConfigurationService(
            mockPluginInterface,
            mockObjectTable,
            mockFramework,
            mockCondition,
            player => 73u);

        int profileLoadedCount = 0;
        service.ProfileLoaded += () => profileLoadedCount++;

        // While loading between areas, nothing should resolve
        mockCondition[ConditionFlag.BetweenAreas].Returns(true);
        mockFramework.Update += Raise.Event<IFramework.OnUpdateDelegate>(mockFramework);
        Assert.Equal(0, profileLoadedCount);

        // Finish loading: Tick 1 resolves player identity and fires ProfileLoaded once
        mockCondition[ConditionFlag.BetweenAreas].Returns(false);
        mockFramework.Update += Raise.Event<IFramework.OnUpdateDelegate>(mockFramework);
        Assert.Equal(1, profileLoadedCount);
        var _ = mockPlayer.Received(2).Name; // Null check + TextValue read on initial resolution
        mockPlayer.ClearReceivedCalls();

        var profile = service.GetCurrentProfile();
        Assert.Equal("Ysaline", profile.CharacterName);
        Assert.Equal(42UL, profile.CharacterId);

        // Subsequent ticks with unchanged identity must short-circuit without reading Name
        for (int i = 0; i < 50; i++)
            mockFramework.Update += Raise.Event<IFramework.OnUpdateDelegate>(mockFramework);

        Assert.Equal(1, profileLoadedCount);
        var __ = mockPlayer.DidNotReceive().Name;

        // Logout resets identity and fires ProfileLoaded
        mockObjectTable.LocalPlayer.Returns((IPlayerCharacter?)null);
        mockFramework.Update += Raise.Event<IFramework.OnUpdateDelegate>(mockFramework);
        Assert.Equal(2, profileLoadedCount);
    }
}