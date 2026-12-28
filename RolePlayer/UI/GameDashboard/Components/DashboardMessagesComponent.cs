namespace RolePlayer.UI.GameDashboard.Components;

using Dalamud.Bindings.ImGui;
using RolePlayer.Core.GameEngine.Models;
using RolePlayer.UI.GameDashboard.Contracts;
using RolePlayer.UI.Localization.Contracts;
using System;

public class DashboardMessagesComponent {
    private IGameDashboardPresenter presenter;
    private ILocalizationService localization;

    public DashboardMessagesComponent(IGameDashboardPresenter presenter, ILocalizationService localization) {
        this.presenter = presenter;
        this.localization = localization;
    }

    public void Draw(bool useCollapsingHeader = true) {
        if (this.presenter.SelectedGame == null) return;
        var game = this.presenter.SelectedGame;

        bool shouldDraw = useCollapsingHeader
            ? ImGui.CollapsingHeader(this.localization.Translate("host_messages_title"))
            : true;

        if (!useCollapsingHeader) {
            ImGui.TextUnformatted(this.localization.Translate("host_messages_title"));
        }

        if (shouldDraw) {
            bool messagesChanged = false;

            ImGui.Spacing();
            ImGui.TextDisabled(this.localization.Translate("host_messages_desc"));
            ImGui.Spacing();

            foreach (var stage in game.Stages) {
                bool stageNodeOpen = ImGui.TreeNodeEx($"{this.localization.Translate("host_stage_prefix", stage.Name)}###MsgStage_{stage.Id}", ImGuiTreeNodeFlags.DefaultOpen);

                if (stageNodeOpen) {
                    for (int i = 0; i < stage.OnEnterActions.Count; i++) {
                        var action = stage.OnEnterActions[i];
                        if (action.ActionType.Equals("BroadcastMessage", StringComparison.OrdinalIgnoreCase)) {
                            messagesChanged |= this.DrawMessageInput($"##msg_enter_{stage.Id}_{i}", this.localization.Translate("host_enter_action_prefix", i + 1), action);
                        }
                    }

                    for (int m = 0; m < stage.ActiveModules.Count; m++) {
                        var module = stage.ActiveModules[m];
                        for (int a = 0; a < module.OnTriggerActions.Count; a++) {
                            var action = module.OnTriggerActions[a];
                            if (action.ActionType.Equals("BroadcastMessage", StringComparison.OrdinalIgnoreCase)) {
                                messagesChanged |= this.DrawMessageInput($"##msg_mod_{stage.Id}_{m}_{a}", this.localization.Translate("host_trigger_action_prefix", module.ModuleType, a + 1), action);
                            }
                        }
                    }
                    ImGui.TreePop();
                }
            }

            if (messagesChanged) this.presenter.SaveGameConfig();
        }
    }

    private bool DrawMessageInput(string id, string label, GameActionConfig action) {
        bool changed = false;
        ImGui.TextDisabled(label);

        string val = action.Parameters.TryGetValue("Message", out var msg) ? msg : string.Empty;

        ImGui.SetNextItemWidth(-1f);
        if (ImGui.InputText(id, ref val, 512)) {
            action.Parameters["Message"] = val;
            changed = true;
        }

        ImGui.Spacing();
        return changed;
    }
}