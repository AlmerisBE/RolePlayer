namespace RolePlayer.Tests.API.GameData.Providers;

using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Plugin.Services;
using NSubstitute;
using RolePlayer.API.GameData.Providers;
using Xunit;

public class LuminaEmotePathProviderTests {
    [Fact]
    public void OnFrameworkUpdate_ThrottlesCustomizeReadsUntilIntervalOrAddressChange() {
        var dataManager = Substitute.For<IDataManager>();
        var objectTable = Substitute.For<IObjectTable>();
        var framework = Substitute.For<IFramework>();

        var player = Substitute.For<IPlayerCharacter>();
        player.Address.Returns(0x2000);
        objectTable.LocalPlayer.Returns(player);

        int customizeReads = 0;
        (byte Race, byte Gender, byte Clan) currentCustomize = (6, 1, 1);

        using var provider = new LuminaEmotePathProvider(
            dataManager,
            objectTable,
            framework,
            _ => {
                customizeReads++;
                return currentCustomize;
            });

        // Tick 1: initial player detection reads Customize once
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        Assert.Equal(1, customizeReads);

        // Next 59 ticks: throttled, reader is not invoked
        for (int i = 0; i < 59; i++)
            framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);

        Assert.Equal(1, customizeReads);

        // 60th elapsed tick: re-checks Customize once
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        Assert.Equal(2, customizeReads);

        // Address change triggers immediate refresh without waiting 60 frames
        player.Address.Returns(0x3000);
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        Assert.Equal(3, customizeReads);
    }
}