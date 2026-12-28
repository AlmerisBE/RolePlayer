namespace RolePlayer.UI.GameDashboard.Components;

using Dalamud.Bindings.ImGui;
using RolePlayer.Core.GameEngine.Models;
using RolePlayer.UI.GameDashboard.Contracts;
using RolePlayer.UI.Localization.Contracts;
using System;
using System.Numerics;

public class DashboardHeaderComponent {
    private static readonly Vector4 ColorGreen = new(0.28f, 0.88f, 0.42f, 1.0f);
    private static readonly Vector4 ColorGold = new(0.95f, 0.78f, 0.25f, 1.0f);
    private static readonly Vector4 ColorMuted = new(0.68f, 0.68f, 0.68f, 1.0f);

    private readonly IGameDashboardPresenter presenter;
    private readonly ILocalizationService localization;
    private readonly ICasinoDashboardWindow casinoWindow;

    public DashboardHeaderComponent(
        IGameDashboardPresenter presenter,
        ILocalizationService localization,
        ICasinoDashboardWindow casinoWindow) {
        this.presenter = presenter;
        this.localization = localization;
        this.casinoWindow = casinoWindow;
    }

    public void Draw(Action? onOpenConfig = null) {
        var isRunning = this.presenter.CurrentState != SessionState.Inactive;
        var isCasinoActive = this.presenter.IsCasinoActive;

        // Left: Selected game + live stage/state + timer + compact config pill
        ImGui.AlignTextToFramePadding();
        string gameName = this.presenter.SelectedGame?.Name ?? this.localization.Translate("host_select_game");
        ImGui.TextColored(this.presenter.SelectedGame != null ? ColorGold : ColorMuted, gameName);

        ImGui.SameLine();
        string statusText = isRunning
            ? this.presenter.CurrentStageName
            : this.localization.Translate($"host_state_{this.presenter.CurrentState.ToString().ToLowerInvariant()}");
        ImGui.TextColored(isRunning ? ColorGreen : ColorMuted, $"● {statusText}");

        if (isRunning && this.presenter.RemainingTimers.Count > 0) {
            var firstTimer = this.presenter.RemainingTimers[0];
            ImGui.SameLine();
            ImGui.TextColored(ColorGold, $"{Math.Floor(firstTimer.TotalMinutes):00}:{firstTimer.Seconds:00}");
        }

        ImGui.SameLine();
        string broadcastChannelKey = $"channel_{this.presenter.SelectedBroadcastChannel.ToString().ToLowerInvariant()}";
        string channelsSummary = this.presenter.SelectedChannels.Count == 0
            ? this.localization.Translate("host_no_channel")
            : this.localization.Translate("host_channels_selected", this.presenter.SelectedChannels.Count);
        string configPill = $"{this.localization.Translate(broadcastChannelKey)} · {channelsSummary} · {this.presenter.SelectedMessageLanguage.ToDisplayName()}";

        ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.22f, 0.22f, 0.25f, 0.70f));
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.30f, 0.30f, 0.35f, 0.90f));
        if (ImGui.SmallButton($"{configPill}##HostQuickConfig")) {
            onOpenConfig?.Invoke();
        }
        ImGui.PopStyleColor(2);
        if (ImGui.IsItemHovered()) {
            ImGui.SetTooltip(this.localization.Translate("host_quick_config_tooltip"));
        }

        // Right: Start/Stop Session + Casino Mode button
        string sessionLabel = isRunning
            ? this.localization.Translate("host_stop_session")
            : this.localization.Translate("host_start_session");
        string casinoLabel = this.localization.Translate("casino_mode_button");

        float paddingX = ImGui.GetStyle().FramePadding.X * 2f;
        float spacingX = ImGui.GetStyle().ItemSpacing.X;
        float sessionBtnWidth = Math.Max(125f, ImGui.CalcTextSize(sessionLabel).X + paddingX + 4f);
        float casinoBtnWidth = Math.Max(110f, ImGui.CalcTextSize(casinoLabel).X + paddingX + 4f);
        float totalRightWidth = sessionBtnWidth + spacingX + casinoBtnWidth;

        float lastItemEndX = ImGui.GetItemRectMax().X - ImGui.GetWindowPos().X;
        float rightStartX = ImGui.GetWindowContentRegionMax().X - totalRightWidth;
        if (rightStartX >= lastItemEndX + spacingX) {
            ImGui.SameLine(rightStartX);
        }

        if (!isRunning) {
            bool startDisabled = this.presenter.SelectedGame == null || this.presenter.SelectedChannels.Count == 0 || isCasinoActive;
            ImGui.BeginDisabled(startDisabled);
            ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.2f, 0.6f, 0.2f, 1.0f));
            if (ImGui.Button(sessionLabel, new Vector2(sessionBtnWidth, 0))) {
                this.presenter.StartSession();
            }
            ImGui.PopStyleColor();
            if (isCasinoActive && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) {
                ImGui.SetTooltip(this.localization.Translate("host_blocked_by_casino"));
            }
            ImGui.EndDisabled();
        }
        else {
            ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.8f, 0.2f, 0.2f, 1.0f));
            if (ImGui.Button(sessionLabel, new Vector2(sessionBtnWidth, 0))) {
                this.presenter.StopSession();
            }
            ImGui.PopStyleColor();
        }

        ImGui.SameLine();
        ImGui.BeginDisabled(isRunning);
        ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.75f, 0.52f, 0.14f, 1.0f));
        if (ImGui.Button(casinoLabel, new Vector2(casinoBtnWidth, 0))) {
            this.casinoWindow.OpenCasinoWindow();
        }
        ImGui.PopStyleColor();
        if (isRunning && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) {
            ImGui.SetTooltip(this.localization.Translate("casino_mode_disabled_tooltip"));
        }
        ImGui.EndDisabled();
    }
}