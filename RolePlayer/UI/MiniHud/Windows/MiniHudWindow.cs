namespace RolePlayer.UI.MiniHud.Windows;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.Core.Emotes.Models;
using RolePlayer.UI.Localization.Contracts;
using RolePlayer.UI.MiniHud.Contracts;
using System;
using System.Numerics;

public class MiniHudWindow : Window, IDisposable {
    private IMiniHudPresenter presenter;
    private IActiveEmoteTracker activeEmoteTracker;
    private IEmoteExecutionService executionService;
    private ILocalizationService localization;
    private IFramework framework;

    private bool isDisposed = false;

    public MiniHudWindow(
        IMiniHudPresenter presenter,
        IActiveEmoteTracker activeEmoteTracker,
        IEmoteExecutionService executionService,
        ILocalizationService localization,
        IFramework framework)
        : base(
            "RolePlayer Mini-HUD###RolePlayer_MiniHud",
            ImGuiWindowFlags.NoTitleBar |
            ImGuiWindowFlags.NoScrollbar |
            ImGuiWindowFlags.AlwaysAutoResize |
            ImGuiWindowFlags.NoFocusOnAppearing |
            ImGuiWindowFlags.NoNav) {

        this.presenter = presenter;
        this.activeEmoteTracker = activeEmoteTracker;
        this.executionService = executionService;
        this.localization = localization;
        this.framework = framework;

        this.SizeCondition = ImGuiCond.Always;
        this.IsOpen = this.presenter.ShouldDisplayHud();

        this.activeEmoteTracker.ActiveEmoteChanged += this.OnActiveEmoteChanged;
        this.framework.Update += this.OnFrameworkUpdate;
    }

    private void OnActiveEmoteChanged(ActiveEmoteSnapshot? _) {
        this.IsOpen = this.presenter.ShouldDisplayHud();
    }

    private void OnFrameworkUpdate(IFramework fw) {
        this.IsOpen = this.presenter.ShouldDisplayHud();
    }

    public override void PreDraw() {
        var config = this.presenter.Config;

        ImGui.SetNextWindowPos(new Vector2(120f, 120f), ImGuiCond.FirstUseEver, Vector2.Zero);

        if (config.IsLocked) this.Flags |= ImGuiWindowFlags.NoMove;
        else this.Flags &= ~ImGuiWindowFlags.NoMove;

        if (config.IsLocked && config.BackgroundAlpha <= 0.01f) this.Flags |= ImGuiWindowFlags.NoBackground;
        else this.Flags &= ~ImGuiWindowFlags.NoBackground;

        this.BgAlpha = config.IsLocked ? config.BackgroundAlpha : Math.Max(0.75f, config.BackgroundAlpha);

        float pad = MathF.Round(8f * config.Scale);
        float spacing = MathF.Round(6f * config.Scale);

        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(pad, pad));
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(spacing, MathF.Round(3f * config.Scale)));
    }

    public override void Draw() {
        var config = this.presenter.Config;
        ImGui.SetWindowFontScale(config.Scale);

        int renderedWidgets = 0;

        foreach (var widget in this.presenter.Widgets) {
            if (!this.presenter.ShouldRenderWidget(widget)) continue;

            if (renderedWidgets > 0) {
                ImGui.Spacing();
                ImGui.Separator();
                ImGui.Spacing();
            }

            widget.Draw(config.Scale);
            renderedWidgets++;
        }

        if (renderedWidgets == 0)
            ImGui.TextDisabled(this.localization.Translate("minihud_no_widgets"));

        ImGui.SetWindowFontScale(1.0f);

        this.DrawContextMenu();
    }

    public override void PostDraw() {
        ImGui.PopStyleVar(2);
    }

    private void DrawContextMenu() {
        if (!ImGui.BeginPopupContextWindow("MiniHudContextMenu")) return;

        var config = this.presenter.Config;
        var activeEmote = this.activeEmoteTracker.CurrentEmote;

        if (activeEmote != null) {
            if (!string.IsNullOrWhiteSpace(activeEmote.LocalizedCommand) &&
                ImGui.MenuItem(this.localization.Translate("browser_ctx_copy")))
                ImGui.SetClipboardText(activeEmote.LocalizedCommand);

            if (activeEmote.HasVariations &&
                ImGui.MenuItem(this.localization.Translate("minihud_ctx_cpose")))
                this.executionService.CyclePose();

            ImGui.Separator();
        }

        if (ImGui.MenuItem(this.localization.Translate("minihud_config_lock"), "", config.IsLocked))
            this.presenter.ToggleLock();

        if (ImGui.MenuItem(this.localization.Translate("minihud_config_hide_idle"), "", config.HideWhenIdle))
            this.presenter.SetHideWhenIdle(!config.HideWhenIdle);

        ImGui.Separator();

        if (ImGui.MenuItem(this.localization.Translate("minihud_ctx_hide")))
            this.presenter.SetVisibility(false);

        ImGui.EndPopup();
    }

    public void Dispose() {
        if (this.isDisposed) return;
        this.isDisposed = true;

        this.framework.Update -= this.OnFrameworkUpdate;
        this.activeEmoteTracker.ActiveEmoteChanged -= this.OnActiveEmoteChanged;
        GC.SuppressFinalize(this);
    }
}