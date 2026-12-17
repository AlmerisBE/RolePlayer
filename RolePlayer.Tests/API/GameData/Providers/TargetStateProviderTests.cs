namespace RolePlayer.Tests.API.GameData.Providers;

using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Plugin.Services;
using NSubstitute;
using RolePlayer.API.GameData.Providers;
using RolePlayer.API.GameEvents.Services;
using Xunit;

public class TargetStateProviderTests {
    [Fact]
    public void TryGetTargetState_IgnoresNonCharacterObjectsAndPrefersSoftTarget() {
        var targetManager = Substitute.For<ITargetManager>();
        var objectTable = Substitute.For<IObjectTable>();
        var dataManager = Substitute.For<IDataManager>();
        var normalizer = new PlayerNameNormalizer();

        targetManager.SoftTarget.Returns((IGameObject?)null);

        var localPlayer = Substitute.For<IPlayerCharacter>();
        localPlayer.Address.Returns(0x0500);
        localPlayer.GameObjectId.Returns(1UL);
        objectTable.LocalPlayer.Returns(localPlayer);

        var doorObject = Substitute.For<IGameObject>();
        doorObject.Address.Returns(0x1000);
        targetManager.Target.Returns(doorObject);

        var provider = new TargetStateProvider(
            targetManager,
            objectTable,
            dataManager,
            normalizer,
            chara => chara.GameObjectId == 20UL ? 55u : 12u,
            chara => chara.GameObjectId == 20UL ? 56u : 73u,
            worldId => worldId == 56u ? "Phoenix" : "Moogle");

        // Non-ICharacter objects (housing items, doors) must not read EmoteController
        Assert.False(provider.TryGetTargetState(out _));

        // Hard target character resolves state
        var hardTarget = Substitute.For<IPlayerCharacter>();
        hardTarget.Address.Returns(0x2000);
        hardTarget.GameObjectId.Returns(10UL);
        hardTarget.Name.Returns(new SeString(new TextPayload("Hard Target")));
        targetManager.Target.Returns(hardTarget);

        Assert.True(provider.TryGetTargetState(out var hardState));
        Assert.Equal(10UL, hardState.TargetObjectId);
        Assert.Equal(12u, hardState.ActiveEmoteId);
        Assert.True(hardState.IsPlayer);
        Assert.Equal("Hard Target", provider.ResolveCurrentTargetName());

        // Soft target overrides hard target and appends cross-world server suffix
        var softTarget = Substitute.For<IPlayerCharacter>();
        softTarget.Address.Returns(0x3000);
        softTarget.GameObjectId.Returns(20UL);
        softTarget.Name.Returns(new SeString(new TextPayload("Soft Guest")));
        targetManager.SoftTarget.Returns(softTarget);

        Assert.True(provider.TryGetTargetState(out var softState));
        Assert.Equal(20UL, softState.TargetObjectId);
        Assert.Equal(55u, softState.ActiveEmoteId);
        Assert.Equal("Soft Guest@Phoenix", provider.ResolveCurrentTargetName());
    }
}