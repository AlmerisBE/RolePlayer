namespace RolePlayer.Tests.UI.Input.Components;

using Dalamud.Interface;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using NSubstitute;
using RolePlayer.Core.Configuration.Models;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.Core.Macros.Contracts;
using RolePlayer.UI.Input.Components;
using RolePlayer.UI.Input.Contracts;
using RolePlayer.UI.Localization.Contracts;
using Xunit;

public class HotkeyAssignerModalTests {
    [Fact]
    public void Watchdog_ResumesHotkeyServiceAutomatically_WhenParentPanelStopsDrawingModal() {
        var keyState = Substitute.For<IKeyState>();
        var hotkeyService = Substitute.For<IHotkeyService>();
        var localization = Substitute.For<ILocalizationService>();
        var emoteCache = Substitute.For<IEmoteCache>();
        var macroService = Substitute.For<IMacroManagementService>();
        var pluginInterface = Substitute.For<IDalamudPluginInterface>();
        var uiBuilder = Substitute.For<IUiBuilder>();
        pluginInterface.UiBuilder.Returns(uiBuilder);

        using var modal = new HotkeyAssignerModal(keyState, hotkeyService, localization, emoteCache, macroService, pluginInterface);

        modal.BeginCaptureSession(new ActionReference { Type = ActionType.Emote, EmoteId = 10 });
        Assert.True(modal.IsOpen);
        hotkeyService.Received(1).Suspend();

        // Frame 1 watchdog tick clears the drawn flag and waits for modal.Draw()
        uiBuilder.Draw += Raise.Event<System.Action>();
        Assert.True(modal.IsOpen);
        hotkeyService.DidNotReceive().Resume();

        // Parent panel closed without calling modal.Draw(): Frame 2 watchdog tick releases suspension
        uiBuilder.Draw += Raise.Event<System.Action>();
        Assert.False(modal.IsOpen);
        hotkeyService.Received(1).Resume();
    }
}