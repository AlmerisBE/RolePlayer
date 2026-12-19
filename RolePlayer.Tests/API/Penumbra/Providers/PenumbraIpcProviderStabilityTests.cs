namespace RolePlayer.Tests.API.Penumbra.Providers;

using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;
using global::Penumbra.Api.Enums;
using NSubstitute;
using RolePlayer.API.Penumbra.Contracts;
using RolePlayer.API.Penumbra.Providers;
using RolePlayer.Core.Logging.Contracts;
using System;
using Xunit;

public class PenumbraIpcProviderStabilityTests {
    [Fact]
    public void NotifyModSettingChanged_CoalescesRapidEventBurstsOntoFrameworkDebounce() {
        var pluginInterface = Substitute.For<IDalamudPluginInterface>();
        var pathProvider = Substitute.For<IEmotePathProvider>();
        var logger = Substitute.For<ILoggerService>();
        var framework = Substitute.For<IFramework>();
        var objectTable = Substitute.For<IObjectTable>();

        long fakeTick = 10_000;
        using var provider = new PenumbraIpcProvider(
            pluginInterface,
            pathProvider,
            logger,
            framework,
            objectTable,
            () => fakeTick);

        int refreshEvents = 0;
        provider.ModStateChanged += () => refreshEvents++;

        // First event fires immediately
        provider.NotifyModSettingChanged(ModSettingChange.EnableState, Guid.NewGuid(), "ModA", false);
        Assert.Equal(1, refreshEvents);

        // 25 burst events within 200ms must NOT fire synchronously
        fakeTick += 10;
        for (int i = 0; i < 25; i++)
            provider.NotifyModSettingChanged(ModSettingChange.EnableState, Guid.NewGuid(), $"Mod_{i}", false);

        Assert.Equal(1, refreshEvents);

        // After 15 framework ticks, the coalesced trailing refresh fires exactly once
        for (int i = 0; i < 14; i++)
            framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        Assert.Equal(1, refreshEvents);

        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        Assert.Equal(2, refreshEvents);
    }

    [Fact]
    public void OnFrameworkUpdate_RecoversAutomaticallyAfterTransientResolvePlayerPathFailure() {
        var pluginInterface = Substitute.For<IDalamudPluginInterface>();
        var pathProvider = Substitute.For<IEmotePathProvider>();
        var logger = Substitute.For<ILoggerService>();
        var framework = Substitute.For<IFramework>();
        var objectTable = Substitute.For<IObjectTable>();

        var localPlayer = Substitute.For<IPlayerCharacter>();
        objectTable.LocalPlayer.Returns(localPlayer);

        var resolveSub = Substitute.For<ICallGateSubscriber<string, string>>();
        bool throwOnResolve = true;
        resolveSub.InvokeFunc(Arg.Any<string>()).Returns(_ => {
            if (throwOnResolve) throw new InvalidOperationException("Transient Penumbra reload");
            return @"C:\Penumbra\DancePack\chara\human\c0101\animation\a0001\bt_common\emote\dance.pap";
        });
        pluginInterface.GetIpcSubscriber<string, string>("Penumbra.ResolvePlayerPath").Returns(resolveSub);

        pathProvider.GetEmoteGamePaths(55u).Returns(new[] { "chara/human/c0101/animation/a0001/bt_common/emote/dance.pap" });

        using var provider = new PenumbraIpcProvider(pluginInterface, pathProvider, logger, framework, objectTable);

        // Transient IPC failure disables Penumbra temporarily and returns empty
        Assert.Equal(string.Empty, provider.GetModNameModifyingEmote(55u));

        // Penumbra stabilizes; after 300 framework ticks, recovery probe restores availability
        throwOnResolve = false;
        int refreshes = 0;
        provider.ModStateChanged += () => refreshes++;

        for (int i = 0; i < 300; i++)
            framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);

        Assert.Equal(1, refreshes);
        Assert.Equal("DancePack", provider.GetModNameModifyingEmote(55u));
    }
}