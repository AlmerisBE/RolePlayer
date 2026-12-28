namespace RolePlayer.UI.GameDashboard.Components;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using RolePlayer.UI.Localization.Contracts;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

public class GameStageEditorComponent {
    private static readonly Vector4 ColorRed = new(0.95f, 0.35f, 0.35f, 1.0f);
    private static readonly Vector4 ColorGold = new(0.95f, 0.78f, 0.25f, 1.0f);

    private readonly ILocalizationService localization;

    private readonly string[] moduleTypes = { "ChatListener", "DiceListener", "EmoteListener", "TimerListener" };
    private readonly string[] actionTypes;
    private readonly string[] triggerTypes = { "Manual", "Auto", "OnEvent" };

    private readonly Dictionary<string, string> pendingKeyEdits = new();

    public GameStageEditorComponent(ILocalizationService localization, IEnumerable<IGameActionHandler> actionHandlers) {
        this.localization = localization;
        this.actionTypes = actionHandlers
            .Select(h => h.ActionType)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(a => a, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public void ResetTransientState() {
        this.pendingKeyEdits.Clear();
    }

    public void Draw(GameDefinition game, ref bool changed) {
        ImGui.TextColored(ColorGold, this.localization.Translate("games_editor_stages"));
        ImGui.SameLine();

        if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Plus, this.localization.Translate("games_editor_add_stage"))) {
            game.Stages.Add(new GameStage { Id = GenerateUniqueStageId(game.Stages), Name = "New Stage" });
            changed = true;
        }

        if (HasDuplicateOrEmptyStageIds(game.Stages)) {
            ImGui.Spacing();
            ImGui.TextColored(ColorRed, this.localization.Translate("games_editor_stage_id_warning"));
        }

        ImGui.Spacing();

        int stageToRemove = -1;
        int stageMoveUp = -1;
        int stageMoveDown = -1;

        for (int i = 0; i < game.Stages.Count; i++) {
            var stage = game.Stages[i];

            ImGui.PushID($"Stage_{i}");
            string startTag = i == 0 ? $" [{this.localization.Translate("games_editor_stage_initial")}]" : string.Empty;
            if (ImGui.CollapsingHeader($"{stage.Name} ({stage.Id}){startTag}###Header_{i}")) {
                ImGui.Indent();
                ImGui.Spacing();

                // Reorder & delete controls for this stage
                ImGui.PushFont(UiBuilder.IconFont);
                ImGui.BeginDisabled(i == 0);
                if (ImGui.SmallButton($"{FontAwesomeIcon.ArrowUp.ToIconString()}##StageUp")) stageMoveUp = i;
                ImGui.EndDisabled();

                ImGui.SameLine();
                ImGui.BeginDisabled(i == game.Stages.Count - 1);
                if (ImGui.SmallButton($"{FontAwesomeIcon.ArrowDown.ToIconString()}##StageDown")) stageMoveDown = i;
                ImGui.EndDisabled();
                ImGui.PopFont();

                ImGui.SameLine();
                ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.8f, 0.2f, 0.2f, 1.0f));
                if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Trash, this.localization.Translate("games_editor_delete_stage"))) {
                    stageToRemove = i;
                }
                ImGui.PopStyleColor();

                ImGui.Spacing();

                this.DrawStageCoreFields(stage, ref changed);

                ImGui.Spacing();
                ImGui.Separator();
                ImGui.Spacing();

                this.DrawActionsListEditor("On Enter Actions (Auto)", $"enter_{i}", stage.OnEnterActions, ref changed);

                ImGui.Spacing();
                ImGui.Separator();
                ImGui.Spacing();

                this.DrawModulesEditor(stage, i, ref changed);

                ImGui.Spacing();
                ImGui.Separator();
                ImGui.Spacing();

                this.DrawTransitionsEditor(game, stage, ref changed);

                ImGui.Unindent();
                ImGui.Spacing();
            }
            ImGui.PopID();
        }

        if (stageMoveUp > 0) {
            (game.Stages[stageMoveUp - 1], game.Stages[stageMoveUp]) =
                (game.Stages[stageMoveUp], game.Stages[stageMoveUp - 1]);
            changed = true;
        }
        else if (stageMoveDown >= 0 && stageMoveDown < game.Stages.Count - 1) {
            (game.Stages[stageMoveDown + 1], game.Stages[stageMoveDown]) =
                (game.Stages[stageMoveDown], game.Stages[stageMoveDown + 1]);
            changed = true;
        }
        else if (stageToRemove >= 0) {
            game.Stages.RemoveAt(stageToRemove);
            changed = true;
        }
    }

    private void DrawStageCoreFields(GameStage stage, ref bool changed) {
        string id = stage.Id;
        ImGui.SetNextItemWidth(160f);
        if (ImGui.InputTextWithHint("##StageId", this.localization.Translate("games_editor_stage_id"), ref id, 64)) {
            stage.Id = id.Replace(" ", "_").ToLowerInvariant();
            changed = true;
        }

        ImGui.SameLine();
        string name = stage.Name;
        ImGui.SetNextItemWidth(-1f);
        if (ImGui.InputTextWithHint("##StageName", this.localization.Translate("games_editor_stage_name"), ref name, 128)) {
            stage.Name = name;
            changed = true;
        }

        string desc = stage.GmDescription;
        ImGui.SetNextItemWidth(-1f);
        if (ImGui.InputTextMultiline("##StageDesc", ref desc, 512, new Vector2(-1, ImGui.GetTextLineHeight() * 3))) {
            stage.GmDescription = desc;
            changed = true;
        }
        if (ImGui.IsItemHovered()) ImGui.SetTooltip(this.localization.Translate("games_editor_stage_desc"));
    }

    private void DrawModulesEditor(GameStage stage, int stageIndex, ref bool changed) {
        ImGui.TextDisabled(this.localization.Translate("games_editor_modules"));
        ImGui.SameLine();
        if (ImGui.SmallButton($"+ {this.localization.Translate("games_editor_add_module")}")) {
            stage.ActiveModules.Add(new GameModuleConfig { ModuleType = "ChatListener" });
            changed = true;
        }

        int moduleToRemove = -1;

        for (int i = 0; i < stage.ActiveModules.Count; i++) {
            var module = stage.ActiveModules[i];
            ImGui.PushID($"Module_{i}");

            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();

            ImGui.SetNextItemWidth(160f);
            if (ImGui.BeginCombo("##ModuleType", module.ModuleType)) {
                foreach (var type in this.moduleTypes) {
                    if (ImGui.Selectable(type, module.ModuleType == type)) {
                        module.ModuleType = type;
                        changed = true;
                    }
                }
                ImGui.EndCombo();
            }

            ImGui.SameLine();
            ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.8f, 0.2f, 0.2f, 1.0f));
            ImGui.PushFont(UiBuilder.IconFont);
            if (ImGui.SmallButton(FontAwesomeIcon.Trash.ToIconString())) moduleToRemove = i;
            ImGui.PopFont();
            ImGui.PopStyleColor();

            ImGui.Indent();
            this.DrawDictionaryEditor("Parameters", $"mod_{stageIndex}_{i}", module.Parameters, ref changed);
            this.DrawStringListEditor(this.localization.Translate("games_editor_conditions"), $"cond_{stageIndex}_{i}", module.ConditionExpressions, ref changed);
            this.DrawActionsListEditor(this.localization.Translate("games_editor_actions"), $"modact_{stageIndex}_{i}", module.OnTriggerActions, ref changed);
            ImGui.Unindent();

            ImGui.PopID();
        }

        if (moduleToRemove >= 0) {
            stage.ActiveModules.RemoveAt(moduleToRemove);
            changed = true;
        }
    }

    private void DrawActionsListEditor(string label, string scopeId, IList<GameActionConfig> actions, ref bool changed) {
        ImGui.TextDisabled(label);
        ImGui.SameLine();
        if (ImGui.SmallButton($"+ {this.localization.Translate("games_editor_add_action")}##{scopeId}")) {
            actions.Add(new GameActionConfig { ActionType = "BroadcastMessage" });
            changed = true;
        }

        int actionToRemove = -1;
        int actionMoveUp = -1;
        int actionMoveDown = -1;

        for (int i = 0; i < actions.Count; i++) {
            var action = actions[i];
            ImGui.PushID($"Action_{scopeId}_{i}");

            ImGui.Spacing();
            ImGui.SetNextItemWidth(185f);
            if (ImGui.BeginCombo("##ActionType", action.ActionType)) {
                foreach (var type in this.actionTypes) {
                    if (ImGui.Selectable(type, action.ActionType == type)) {
                        action.ActionType = type;
                        changed = true;
                    }
                }
                ImGui.EndCombo();
            }

            if (SupportsAudienceParameter(action.ActionType)) {
                ImGui.SameLine();
                string currentAudience = action.Parameters.TryGetValue("Audience", out var aud) && !string.IsNullOrWhiteSpace(aud)
                    ? aud
                    : nameof(MessageAudience.Public);
                ImGui.SetNextItemWidth(135f);
                if (ImGui.BeginCombo($"##Audience_{i}", currentAudience)) {
                    foreach (MessageAudience audVal in Enum.GetValues(typeof(MessageAudience))) {
                        string audName = audVal.ToString();
                        if (ImGui.Selectable(audName, currentAudience.Equals(audName, StringComparison.OrdinalIgnoreCase))) {
                            action.Parameters["Audience"] = audName;
                            changed = true;
                        }
                    }
                    ImGui.EndCombo();
                }
                if (ImGui.IsItemHovered()) ImGui.SetTooltip(this.localization.Translate("games_editor_audience"));
            }

            ImGui.SameLine();
            ImGui.PushFont(UiBuilder.IconFont);
            ImGui.BeginDisabled(i == 0);
            if (ImGui.SmallButton($"{FontAwesomeIcon.ArrowUp.ToIconString()}##ActUp")) actionMoveUp = i;
            ImGui.EndDisabled();

            ImGui.SameLine();
            ImGui.BeginDisabled(i == actions.Count - 1);
            if (ImGui.SmallButton($"{FontAwesomeIcon.ArrowDown.ToIconString()}##ActDown")) actionMoveDown = i;
            ImGui.EndDisabled();

            ImGui.SameLine();
            ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.8f, 0.2f, 0.2f, 1.0f));
            if (ImGui.SmallButton($"{FontAwesomeIcon.Trash.ToIconString()}##ActDel")) actionToRemove = i;
            ImGui.PopStyleColor();
            ImGui.PopFont();

            ImGui.Indent();
            this.DrawDictionaryEditor("Params", $"act_{scopeId}_{i}", action.Parameters, ref changed, compact: true);
            ImGui.Unindent();

            ImGui.PopID();
        }

        if (actionMoveUp > 0) {
            (actions[actionMoveUp - 1], actions[actionMoveUp]) =
                (actions[actionMoveUp], actions[actionMoveUp - 1]);
            changed = true;
        }
        else if (actionMoveDown >= 0 && actionMoveDown < actions.Count - 1) {
            (actions[actionMoveDown + 1], actions[actionMoveDown]) =
                (actions[actionMoveDown], actions[actionMoveDown + 1]);
            changed = true;
        }
        else if (actionToRemove >= 0) {
            actions.RemoveAt(actionToRemove);
            changed = true;
        }
    }

    private void DrawTransitionsEditor(GameDefinition game, GameStage stage, ref bool changed) {
        ImGui.TextDisabled(this.localization.Translate("games_editor_transitions"));
        ImGui.SameLine();
        if (ImGui.SmallButton($"+ {this.localization.Translate("games_editor_add_transition")}")) {
            stage.Transitions.Add(new GameTransition());
            changed = true;
        }

        int transitionToRemove = -1;
        int transitionMoveUp = -1;
        int transitionMoveDown = -1;

        for (int i = 0; i < stage.Transitions.Count; i++) {
            var transition = stage.Transitions[i];
            ImGui.PushID($"Trans_{i}");

            ImGui.SetNextItemWidth(95f);
            if (ImGui.BeginCombo("##TriggerType", transition.TriggerType)) {
                foreach (var type in this.triggerTypes) {
                    if (ImGui.Selectable(type, transition.TriggerType == type)) {
                        transition.TriggerType = type;
                        changed = true;
                    }
                }
                ImGui.EndCombo();
            }

            // Target stage selector combo (lists all existing stages + preserves custom IDs)
            ImGui.SameLine();
            var matchedTarget = game.Stages.FirstOrDefault(s => s.Id.Equals(transition.TargetStageId, StringComparison.OrdinalIgnoreCase));
            bool targetMissing = !string.IsNullOrWhiteSpace(transition.TargetStageId) && matchedTarget == null;
            string targetPreview = matchedTarget != null
                ? $"{matchedTarget.Name} ({matchedTarget.Id})"
                : (string.IsNullOrWhiteSpace(transition.TargetStageId)
                    ? this.localization.Translate("games_editor_transition_target")
                    : transition.TargetStageId);

            if (targetMissing) ImGui.PushStyleColor(ImGuiCol.Text, ColorRed);
            ImGui.SetNextItemWidth(175f);
            if (ImGui.BeginCombo("##TargetCombo", targetPreview)) {
                for (int s = 0; s < game.Stages.Count; s++) {
                    var candidate = game.Stages[s];
                    bool isSel = candidate.Id.Equals(transition.TargetStageId, StringComparison.OrdinalIgnoreCase);
                    if (ImGui.Selectable($"{candidate.Name} ({candidate.Id})##TargetOpt_{s}", isSel)) {
                        transition.TargetStageId = candidate.Id;
                        changed = true;
                    }
                }
                ImGui.EndCombo();
            }
            if (targetMissing) {
                ImGui.PopStyleColor();
                if (ImGui.IsItemHovered()) {
                    ImGui.SetTooltip(this.localization.Translate("games_editor_transition_missing_target", transition.TargetStageId));
                }
            }

            ImGui.SameLine();
            string cond = transition.ConditionExpression;
            ImGui.SetNextItemWidth(160f);
            if (ImGui.InputTextWithHint("##Cond", "Condition", ref cond, 256)) {
                transition.ConditionExpression = cond;
                changed = true;
            }

            ImGui.SameLine();
            ImGui.PushFont(UiBuilder.IconFont);
            ImGui.BeginDisabled(i == 0);
            if (ImGui.SmallButton($"{FontAwesomeIcon.ArrowUp.ToIconString()}##TrUp")) transitionMoveUp = i;
            ImGui.EndDisabled();

            ImGui.SameLine();
            ImGui.BeginDisabled(i == stage.Transitions.Count - 1);
            if (ImGui.SmallButton($"{FontAwesomeIcon.ArrowDown.ToIconString()}##TrDown")) transitionMoveDown = i;
            ImGui.EndDisabled();

            ImGui.SameLine();
            ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.8f, 0.2f, 0.2f, 1.0f));
            if (ImGui.SmallButton($"{FontAwesomeIcon.Trash.ToIconString()}##TrDel")) transitionToRemove = i;
            ImGui.PopStyleColor();
            ImGui.PopFont();

            ImGui.PopID();
        }

        if (transitionMoveUp > 0) {
            (stage.Transitions[transitionMoveUp - 1], stage.Transitions[transitionMoveUp]) =
                (stage.Transitions[transitionMoveUp], stage.Transitions[transitionMoveUp - 1]);
            changed = true;
        }
        else if (transitionMoveDown >= 0 && transitionMoveDown < stage.Transitions.Count - 1) {
            (stage.Transitions[transitionMoveDown + 1], stage.Transitions[transitionMoveDown]) =
                (stage.Transitions[transitionMoveDown], stage.Transitions[transitionMoveDown + 1]);
            changed = true;
        }
        else if (transitionToRemove >= 0) {
            stage.Transitions.RemoveAt(transitionToRemove);
            changed = true;
        }
    }

    private void DrawStringListEditor(string title, string scopeId, List<string> list, ref bool changed) {
        ImGui.TextDisabled(title);
        ImGui.SameLine();
        if (ImGui.SmallButton($"+##add_{scopeId}")) {
            list.Add(string.Empty);
            changed = true;
        }

        int indexToRemove = -1;
        for (int i = 0; i < list.Count; i++) {
            string val = list[i];
            ImGui.SetNextItemWidth(-36f);
            if (ImGui.InputText($"##str_{scopeId}_{i}", ref val, 256)) {
                list[i] = val;
                changed = true;
            }
            ImGui.SameLine();
            ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.8f, 0.2f, 0.2f, 1.0f));
            ImGui.PushFont(UiBuilder.IconFont);
            if (ImGui.SmallButton($"{FontAwesomeIcon.Trash.ToIconString()}##del_{scopeId}_{i}")) indexToRemove = i;
            ImGui.PopFont();
            ImGui.PopStyleColor();
        }

        if (indexToRemove >= 0) {
            list.RemoveAt(indexToRemove);
            changed = true;
        }
    }

    private void DrawDictionaryEditor(string title, string scopeId, Dictionary<string, string> dict, ref bool changed, bool compact = false) {
        if (!compact) {
            ImGui.TextDisabled(title);
            ImGui.SameLine();
        }

        if (ImGui.SmallButton($"+ {title}##add_{scopeId}")) {
            int idx = dict.Count;
            while (dict.ContainsKey($"key_{idx}")) idx++;
            dict[$"key_{idx}"] = string.Empty;
            changed = true;
        }

        if (dict.Count == 0) return;

        string? keyToRemove = null;
        var keys = dict.Keys.ToList();

        for (int i = 0; i < keys.Count; i++) {
            string key = keys[i];
            string val = dict[key];
            string editId = $"{scopeId}_{key}";
            string editKey = this.pendingKeyEdits.TryGetValue(editId, out var buffered) ? buffered : key;

            ImGui.SetNextItemWidth(130f);
            bool enterPressed = ImGui.InputText($"##k_{scopeId}_{i}", ref editKey, 64, ImGuiInputTextFlags.EnterReturnsTrue);
            if (ImGui.IsItemEdited()) {
                this.pendingKeyEdits[editId] = editKey;
            }
            if (enterPressed || ImGui.IsItemDeactivatedAfterEdit()) {
                this.pendingKeyEdits.Remove(editId);
                string trimmed = editKey.Trim();
                if (!string.IsNullOrWhiteSpace(trimmed) && !trimmed.Equals(key, StringComparison.OrdinalIgnoreCase) && !dict.ContainsKey(trimmed)) {
                    dict.Remove(key);
                    dict[trimmed] = val;
                    changed = true;
                    continue;
                }
            }

            ImGui.SameLine();
            int maxLen = key.StartsWith("Message", StringComparison.OrdinalIgnoreCase) ? 1024 : 512;
            ImGui.SetNextItemWidth(-36f);
            if (ImGui.InputText($"##v_{scopeId}_{i}", ref val, maxLen)) {
                dict[key] = val;
                changed = true;
            }

            ImGui.SameLine();
            ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.8f, 0.2f, 0.2f, 1.0f));
            ImGui.PushFont(UiBuilder.IconFont);
            if (ImGui.SmallButton($"{FontAwesomeIcon.Trash.ToIconString()}##del_{scopeId}_{i}")) keyToRemove = key;
            ImGui.PopFont();
            ImGui.PopStyleColor();
        }

        if (keyToRemove != null) {
            dict.Remove(keyToRemove);
            changed = true;
        }
    }

    private static string GenerateUniqueStageId(List<GameStage> stages) {
        var existing = new HashSet<string>(stages.Select(s => s.Id), StringComparer.OrdinalIgnoreCase);
        int idx = stages.Count + 1;
        while (existing.Contains($"stage_{idx}")) idx++;
        return $"stage_{idx}";
    }

    private static bool HasDuplicateOrEmptyStageIds(List<GameStage> stages) {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < stages.Count; i++) {
            if (string.IsNullOrWhiteSpace(stages[i].Id) || !seen.Add(stages[i].Id)) return true;
        }
        return false;
    }

    private static bool SupportsAudienceParameter(string actionType) {
        return actionType.Equals("BroadcastMessage", StringComparison.OrdinalIgnoreCase) ||
               actionType.Equals("BroadcastScores", StringComparison.OrdinalIgnoreCase) ||
               actionType.Equals("BroadcastPayouts", StringComparison.OrdinalIgnoreCase) ||
               actionType.Equals("PlaceBet", StringComparison.OrdinalIgnoreCase) ||
               actionType.Equals("ResolveSlots777", StringComparison.OrdinalIgnoreCase) ||
               actionType.Equals("ResolveCasinoBlackjack", StringComparison.OrdinalIgnoreCase) ||
               actionType.Equals("ResolveDicePoker", StringComparison.OrdinalIgnoreCase) ||
               actionType.Equals("ResolveRoulette", StringComparison.OrdinalIgnoreCase) ||
               actionType.Equals("ResolveDarts", StringComparison.OrdinalIgnoreCase) ||
               actionType.Equals("InitChocoboDerby", StringComparison.OrdinalIgnoreCase) ||
               actionType.Equals("AdvanceChocoboDerby", StringComparison.OrdinalIgnoreCase) ||
               actionType.Equals("ChocoboDerbyStandings", StringComparison.OrdinalIgnoreCase);
    }
}