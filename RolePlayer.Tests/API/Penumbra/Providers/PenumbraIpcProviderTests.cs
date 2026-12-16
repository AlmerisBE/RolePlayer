namespace RolePlayer.Tests.API.Penumbra.Providers;

using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using RolePlayer.API.Penumbra.Contracts;
using RolePlayer.API.Penumbra.Providers;
using RolePlayer.Core.Logging.Contracts;
using System;
using System.Collections.Generic;
using Xunit;

public class PenumbraIpcProviderTests {
    [Fact]
    public void GetModNameModifyingEmote_WhenPenumbraThrows_ShortCircuitsAndDisablesPolling() {
        var mockPluginInterface = Substitute.For<IDalamudPluginInterface>();
        var mockSubscriber = Substitute.For<ICallGateSubscriber<string, string>>();
        var mockEmotePathProvider = Substitute.For<IEmotePathProvider>();
        var mockLogger = Substitute.For<ILoggerService>();
        var mockFramework = Substitute.For<IFramework>();
        var mockObjectTable = Substitute.For<IObjectTable>();

        mockObjectTable.LocalPlayer.Returns(Substitute.For<IPlayerCharacter>());
        mockPluginInterface.GetIpcSubscriber<string, string>("Penumbra.ResolvePlayerPath").Returns(mockSubscriber);
        mockSubscriber.InvokeFunc(Arg.Any<string>()).Throws(new Exception("IPC not registered"));

        mockEmotePathProvider.GetEmoteGamePaths(Arg.Any<uint>())
            .Returns(new List<string> { "chara/action/emote/e0001.pap", "chara/action/emote/e0001_loop.pap" });

        using var provider = new PenumbraIpcProvider(
            mockPluginInterface,
            mockEmotePathProvider,
            mockLogger,
            mockFramework,
            mockObjectTable);

        var result = provider.GetModNameModifyingEmote(1);

        Assert.Equal(string.Empty, result);
        // Must abort immediately on the first throwing path rather than throwing for every path
        mockSubscriber.Received(1).InvokeFunc(Arg.Any<string>());
        mockSubscriber.ClearReceivedCalls();

        // Subsequent framework polling must remain disabled while Penumbra is unavailable
        for (int i = 0; i < 60; i++)
            mockFramework.Update += Raise.Event<IFramework.OnUpdateDelegate>(mockFramework);

        mockSubscriber.DidNotReceiveWithAnyArgs().InvokeFunc(default!);
    }

    [Fact]
    public void OnFrameworkUpdate_PollsTrackedEmotesEveryThirtyFramesAndFiresRefreshOnChange() {
        var mockPluginInterface = Substitute.For<IDalamudPluginInterface>();
        var mockSubscriber = Substitute.For<ICallGateSubscriber<string, string>>();
        var mockEmotePathProvider = Substitute.For<IEmotePathProvider>();
        var mockLogger = Substitute.For<ILoggerService>();
        var mockFramework = Substitute.For<IFramework>();
        var mockObjectTable = Substitute.For<IObjectTable>();

        mockObjectTable.LocalPlayer.Returns(Substitute.For<IPlayerCharacter>());
        mockPluginInterface.GetIpcSubscriber<string, string>("Penumbra.ResolvePlayerPath").Returns(mockSubscriber);

        string resolvedPath = "C:/Penumbra/DancePackA/chara/action/emote/e0001.pap";
        mockSubscriber.InvokeFunc("chara/action/emote/e0001.pap").Returns(ci => resolvedPath);
        mockEmotePathProvider.GetEmoteGamePaths(1).Returns(new[] { "chara/action/emote/e0001.pap" });

        using var provider = new PenumbraIpcProvider(
            mockPluginInterface,
            mockEmotePathProvider,
            mockLogger,
            mockFramework,
            mockObjectTable);

        Assert.Equal("DancePackA", provider.GetModNameModifyingEmote(1));

        bool refreshTriggered = false;
        provider.ModStateChanged += () => refreshTriggered = true;
        resolvedPath = "C:/Penumbra/DancePackB/chara/action/emote/e0001.pap";

        for (int i = 0; i < 29; i++)
            mockFramework.Update += Raise.Event<IFramework.OnUpdateDelegate>(mockFramework);

        Assert.False(refreshTriggered);

        mockFramework.Update += Raise.Event<IFramework.OnUpdateDelegate>(mockFramework);
        Assert.True(refreshTriggered);
    }
}