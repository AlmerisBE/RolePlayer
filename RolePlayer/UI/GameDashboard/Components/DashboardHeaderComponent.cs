namespace RolePlayer.UI.GameDashboard.Components;

using Dalamud.Bindings.ImGui;
using RolePlayer.Core.GameEngine.Models;
using RolePlayer.UI.GameDashboard.Contracts;
using RolePlayer.UI.Localization.Contracts;
using System;
using System.Numerics;

public class DashboardHeaderComponent {
    private IGameDashboardPresenter presenter;
    private ILocalizationService localization;
    private ICasinoDashboardWindow casinoWindow;

    public DashboardHeaderComponent(
        IGameDashboardPresenter presenter,
        ILocalizationService localization,
        ICasinoDashboardWindow casinoWindow) {
        this.presenter = presenter;
        this.localization = localization;
        this.casinoWindow = casinoWindow;
    }

    public void Draw() {
        var isRunning = this.presenter.CurrentState != SessionState.Inactive;
        ImGui.BeginDisabled(isRunning);

        ImGui.AlignTextToFramePadding();
        ImGui.TextDisabled(this.localization.Translate("host_broadcast_channel"));
        ImGui.SameLine();
        ImGui.SetNextItemWidth(120f);

        string broadcastChannelKey = $"channel_{this.presenter.SelectedBroadcastChannel.ToString().ToLowerInvariant()}";
        if (ImGui.BeginCombo("##BroadcastChannel", this.localization.Translate(broadcastChannelKey))) {
            foreach (GameChatChannel channel in Enum.GetValues(typeof(GameChatChannel))) {
                if (channel == GameChatChannel.Tell) continue;
                string channelKey = $"channel_{channel.ToString().ToLowerInvariant()}";
                if (ImGui.Selectable(this.localization.Translate(channelKey), this.presenter.SelectedBroadcastChannel == channel))
                    this.presenter.SetBroadcastChannel(channel);
            }
            ImGui.EndCombo();
        }

        ImGui.SameLine();
        ImGui.Spacing();
        ImGui.SameLine();

        ImGui.AlignTextToFramePadding();
        ImGui.TextDisabled(this.localization.Translate("host_listening_channels"));
        ImGui.SameLine();
        string channelPreview = this.presenter.SelectedChannels.Count == 0 ? this.localization.Translate("host_no_channel") : this.localization.Translate("host_channels_selected", this.presenter.SelectedChannels.Count);
        ImGui.SetNextItemWidth(150f);
        if (ImGui.BeginCombo("##ListeningChannels", channelPreview)) {
            foreach (GameChatChannel channel in Enum.GetValues(typeof(GameChatChannel))) {
                string channelKey = $"channel_{channel.ToString().ToLowerInvariant()}";
                bool isSelected = this.presenter.SelectedChannels.Contains(channel);
                if (ImGui.Checkbox(this.localization.Translate(channelKey), ref isSelected))
                    this.presenter.ToggleChannel(channel);
            }
            ImGui.EndCombo();
        }

        ImGui.EndDisabled();

        ImGui.SameLine();
        ImGui.Spacing();
        ImGui.SameLine();

        ImGui.AlignTextToFramePadding();
        ImGui.TextDisabled(this.localization.Translate("host_message_language"));
        ImGui.SameLine();
        ImGui.SetNextItemWidth(105f);
        if (ImGui.BeginCombo("##MessageLanguage", this.presenter.SelectedMessageLanguage.ToDisplayName())) {
            foreach (var lang in GameMessageLanguageExtensions.All) {
                if (ImGui.Selectable(lang.ToDisplayName(), this.presenter.SelectedMessageLanguage == lang)) {
                    this.presenter.SetMessageLanguage(lang);
                }
            }
            ImGui.EndCombo();
        }

        // US-CAS-11: "Mode Casino" entry point button
        float casinoBtnWidth = 125f;
        float rightPos = ImGui.GetWindowContentRegionMax().X - casinoBtnWidth - 8f;
        if (rightPos > ImGui.GetCursorPosX()) ImGui.SameLine(rightPos);
        else ImGui.SameLine();

        ImGui.BeginDisabled(isRunning);
        ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.75f, 0.52f, 0.14f, 1.0f));
        if (ImGui.Button(this.localization.Translate("casino_mode_button"), new Vector2(casinoBtnWidth, 0))) {
            this.casinoWindow.OpenCasinoWindow();
        }
        ImGui.PopStyleColor();
        if (isRunning && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) {
            ImGui.SetTooltip(this.localization.Translate("casino_mode_disabled_tooltip"));
        }
        ImGui.EndDisabled();
    }
}