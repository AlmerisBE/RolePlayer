namespace RolePlayer.UI.GameDashboard.Windows;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using RolePlayer.UI.Common.Contracts;
using RolePlayer.UI.GameDashboard.Components;
using RolePlayer.UI.Localization.Contracts;
using RolePlayer.UI.MainWindow.Contracts;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Text.Json;

public class GameEditorWindow : Window, IGameEditorWindow {
    private const string TabGeneral = "general";
    private const string TabVariables = "variables";
    private const string TabStages = "stages";
    private const string TabTransfer = "transfer";

    private static readonly string[] ExposedVarTypes = { "String", "Number", "Bool", "Emote" };
    private static readonly string[] InitialVarTypes = { "String", "Number", "Bool" };
    private static readonly string[] HelpLanguageCodes = { "en", "fr", "de", "ja" };

    private static readonly Vector4 ColorGreen = new(0.28f, 0.88f, 0.42f, 1.0f);
    private static readonly Vector4 ColorRed = new(0.95f, 0.35f, 0.35f, 1.0f);
    private static readonly Vector4 ColorGold = new(0.95f, 0.78f, 0.25f, 1.0f);
    private static readonly Vector4 ColorMuted = new(0.68f, 0.68f, 0.68f, 1.0f);

    private readonly ILocalizationService localization;
    private readonly IGameLibraryService libraryService;
    private readonly IGameSerializerService serializerService;
    private readonly ISidebarNavigationComponent sidebarNavigation;
    private readonly GameStageEditorComponent stageEditor;

    // Working copy decoupled from the live GameLibraryService cache until Save
    private GameDefinition? selectedGame;
    private bool isCreatingNew;
    private bool hasUnsavedChanges;
    private string selectedTab = TabGeneral;
    private string statusMessage = string.Empty;
    private bool statusIsError;

    private readonly Dictionary<string, string> pendingKeyEdits = new();

    public GameEditorWindow(
        ILocalizationService localization,
        IGameLibraryService libraryService,
        IGameSerializerService serializerService,
        ISidebarNavigationComponent sidebarNavigation,
        GameStageEditorComponent stageEditor)
        : base("Game Editor###RolePlayer_GameEditor", ImGuiWindowFlags.NoScrollbar) {

        this.localization = localization;
        this.libraryService = libraryService;
        this.serializerService = serializerService;
        this.sidebarNavigation = sidebarNavigation;
        this.stageEditor = stageEditor;

        this.SizeConstraints = new WindowSizeConstraints {
            MinimumSize = new Vector2(780, 620),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue)
        };
    }

    public void OpenForEditing(GameDefinition? game) {
        this.pendingKeyEdits.Clear();
        this.stageEditor.ResetTransientState();
        this.statusMessage = string.Empty;
        this.statusIsError = false;
        this.hasUnsavedChanges = false;
        this.selectedTab = TabGeneral;

        if (game == null) {
            this.isCreatingNew = true;
            this.selectedGame = new GameDefinition { Name = "New Game", Author = "Unknown" };
        }
        else {
            this.isCreatingNew = false;
            var json = this.serializerService.Serialize(game);
            var clone = this.serializerService.Deserialize(json);
            this.selectedGame = clone ?? new GameDefinition { Id = game.Id, Name = game.Name, Author = game.Author };
            NormalizeInitialVariables(this.selectedGame);
        }

        this.IsOpen = true;
        ImGui.SetWindowFocus();
    }

    public override void OnClose() {
        this.selectedGame = null;
        this.isCreatingNew = false;
        this.hasUnsavedChanges = false;
        this.statusMessage = string.Empty;
        this.pendingKeyEdits.Clear();
        this.stageEditor.ResetTransientState();
    }

    public override void PreDraw() {
        string title = this.isCreatingNew
            ? this.localization.Translate("games_create_new")
            : (this.selectedGame?.Name ?? "Game Editor");
        string dirtyMark = this.hasUnsavedChanges ? " *" : string.Empty;
        this.WindowName = $"{title}{dirtyMark}###RolePlayer_GameEditor";
    }

    public override void Draw() {
        var game = this.selectedGame;
        if (game == null) {
            this.IsOpen = false;
            return;
        }

        bool changed = false;

        this.DrawTopBar(game);

        if (!string.IsNullOrEmpty(this.statusMessage)) {
            ImGui.Spacing();
            ImGui.TextColored(this.statusIsError ? ColorRed : ColorGreen, this.statusMessage);
            ImGui.SameLine();
            if (ImGui.SmallButton("X##DismissEditorStatus")) {
                this.statusMessage = string.Empty;
            }
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        if (ImGui.BeginTable("GameEditorShellLayout", 2, ImGuiTableFlags.None)) {
            ImGui.TableSetupColumn("Sidebar", ImGuiTableColumnFlags.WidthFixed, 174f);
            ImGui.TableSetupColumn("Content", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableNextRow();

            ImGui.TableNextColumn();
            this.DrawSidebar(game);

            ImGui.TableNextColumn();
            this.DrawActiveTab(game, ref changed);

            ImGui.EndTable();
        }

        if (changed) {
            this.hasUnsavedChanges = true;
        }
    }

    private void DrawTopBar(GameDefinition game) {
        ImGui.AlignTextToFramePadding();
        string displayName = string.IsNullOrWhiteSpace(game.Name)
            ? this.localization.Translate("games_editor_name")
            : game.Name;
        ImGui.TextColored(ColorGold, displayName);

        if (this.hasUnsavedChanges) {
            ImGui.SameLine();
            ImGui.TextColored(ColorGold, $"● {this.localization.Translate("games_editor_unsaved")}");
        }

        string cancelLabel = this.localization.Translate("games_editor_cancel");
        string saveLabel = this.localization.Translate("games_editor_save");
        float padX = ImGui.GetStyle().FramePadding.X * 2f;
        float spacingX = ImGui.GetStyle().ItemSpacing.X;
        float cancelWidth = Math.Max(85f, ImGui.CalcTextSize(cancelLabel).X + padX + 4f);
        float saveWidth = Math.Max(140f, ImGui.CalcTextSize(saveLabel).X + padX + 4f);
        float totalRightWidth = cancelWidth + spacingX + saveWidth;

        float lastItemEndX = ImGui.GetItemRectMax().X - ImGui.GetWindowPos().X;
        float rightStartX = ImGui.GetWindowContentRegionMax().X - totalRightWidth;
        if (rightStartX >= lastItemEndX + spacingX) {
            ImGui.SameLine(rightStartX);
        }

        if (ImGui.Button(cancelLabel, new Vector2(cancelWidth, 0))) {
            this.IsOpen = false;
            this.OnClose();
            return;
        }

        ImGui.SameLine();
        bool canSave = !string.IsNullOrWhiteSpace(game.Name);
        ImGui.BeginDisabled(!canSave);
        ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.18f, 0.56f, 0.28f, 1.0f));
        if (ImGui.Button(saveLabel, new Vector2(saveWidth, 0))) {
            this.libraryService.SaveGame(game);
            this.isCreatingNew = false;
            this.hasUnsavedChanges = false;
            this.statusIsError = false;
            this.statusMessage = this.localization.Translate("games_editor_save_success");
        }
        ImGui.PopStyleColor();
        ImGui.EndDisabled();
    }

    private void DrawSidebar(GameDefinition game) {
        int varCount = game.InitialVariables.Count;
        string? varBadge = varCount > 0 ? varCount.ToString(CultureInfo.InvariantCulture) : null;

        bool hasStageProblem = game.Stages.Count == 0 || HasDuplicateOrEmptyStageIds(game);
        string? stageBadge = hasStageProblem
            ? "!"
            : game.Stages.Count.ToString(CultureInfo.InvariantCulture);
        Vector4? stageBadgeColor = hasStageProblem ? ColorRed : ColorMuted;

        var items = new List<SidebarNavItem> {
            new(TabGeneral, this.localization.Translate("games_editor_nav_general"), FontAwesomeIcon.Cog),
            new(TabVariables, this.localization.Translate("games_editor_nav_variables"), FontAwesomeIcon.List, varBadge, ColorMuted),
            new(TabStages, this.localization.Translate("games_editor_nav_stages"), FontAwesomeIcon.Play, stageBadge, stageBadgeColor),
            new(TabTransfer, this.localization.Translate("games_editor_nav_transfer"), FontAwesomeIcon.Copy)
        };

        this.selectedTab = this.sidebarNavigation.Draw("GameEditorSidebarNav", items, this.selectedTab, 168f);
    }

    private void DrawActiveTab(GameDefinition game, ref bool changed) {
        if (!ImGui.BeginChild("GameEditorContentScroll", new Vector2(0, 0), false)) {
            ImGui.EndChild();
            return;
        }

        switch (this.selectedTab) {
            case TabVariables:
                this.DrawVariablesAndParamsTab(game, ref changed);
                break;
            case TabStages:
                this.stageEditor.Draw(game, ref changed);
                break;
            case TabTransfer:
                this.DrawTransferTab(game, ref changed);
                break;
            default:
                this.DrawGeneralAndHelpTab(game, ref changed);
                break;
        }

        ImGui.EndChild();
    }

    private void DrawGeneralAndHelpTab(GameDefinition game, ref bool changed) {
        ImGui.TextColored(ColorGold, this.localization.Translate("games_editor_general"));
        ImGui.Spacing();

        string name = game.Name;
        ImGui.SetNextItemWidth(-1f);
        if (ImGui.InputTextWithHint("##GameName", this.localization.Translate("games_editor_name"), ref name, 128)) {
            game.Name = name;
            changed = true;
        }

        string author = game.Author;
        ImGui.SetNextItemWidth(-1f);
        if (ImGui.InputTextWithHint("##GameAuthor", this.localization.Translate("games_editor_author"), ref author, 64)) {
            game.Author = author;
            changed = true;
        }

        string defaultAlias = game.DefaultAlias;
        ImGui.SetNextItemWidth(Math.Min(240f, Math.Max(120f, ImGui.GetContentRegionAvail().X)));
        if (ImGui.InputTextWithHint("##GameDefaultAlias", this.localization.Translate("games_editor_default_alias"), ref defaultAlias, 24)) {
            game.DefaultAlias = defaultAlias.Trim().ToLowerInvariant();
            changed = true;
        }

        string desc = game.Description;
        ImGui.SetNextItemWidth(-1f);
        if (ImGui.InputTextMultiline("##GameDesc", ref desc, 512, new Vector2(-1, ImGui.GetTextLineHeight() * 4))) {
            game.Description = desc;
            changed = true;
        }

        bool allowJoin = game.AllowChatRegistration;
        if (ImGui.Checkbox(this.localization.Translate("games_editor_allow_join"), ref allowJoin)) {
            game.AllowChatRegistration = allowJoin;
            changed = true;
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        // Player !help text (fallback + localized per language)
        ImGui.TextColored(ColorGold, this.localization.Translate("games_editor_help_section"));
        ImGui.PushStyleColor(ImGuiCol.Text, ColorMuted);
        ImGui.TextWrapped(this.localization.Translate("games_editor_help_desc"));
        ImGui.PopStyleColor();
        ImGui.Spacing();

        string fallbackHelp = game.HelpText;
        ImGui.PushStyleColor(ImGuiCol.Text, ColorMuted);
        ImGui.TextWrapped(this.localization.Translate("games_editor_help_fallback"));
        ImGui.PopStyleColor();
        ImGui.SetNextItemWidth(-1f);
        if (ImGui.InputTextMultiline("##GameHelpFallback", ref fallbackHelp, 1024, new Vector2(-1, ImGui.GetTextLineHeight() * 3))) {
            game.HelpText = fallbackHelp;
            changed = true;
        }

        ImGui.Spacing();

        if (ImGui.BeginTabBar("GameEditorHelpLangTabs")) {
            for (int i = 0; i < HelpLanguageCodes.Length; i++) {
                string code = HelpLanguageCodes[i];
                if (ImGui.BeginTabItem(code.ToUpperInvariant())) {
                    game.LocalizedHelpTexts.TryGetValue(code, out var locHelp);
                    string editHelp = locHelp ?? string.Empty;
                    ImGui.SetNextItemWidth(-1f);
                    if (ImGui.InputTextMultiline($"##GameHelp_{code}", ref editHelp, 1024, new Vector2(-1, ImGui.GetTextLineHeight() * 4))) {
                        if (string.IsNullOrWhiteSpace(editHelp)) {
                            game.LocalizedHelpTexts.Remove(code);
                        }
                        else {
                            game.LocalizedHelpTexts[code] = editHelp;
                        }
                        changed = true;
                    }
                    ImGui.EndTabItem();
                }
            }
            ImGui.EndTabBar();
        }
    }

    private void DrawVariablesAndParamsTab(GameDefinition game, ref bool changed) {
        this.DrawGameParametersEditor(game, ref changed);

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        this.DrawExposedVariablesEditor(game, ref changed);

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        this.DrawInitialVariablesEditor(game, ref changed);
    }

    private void DrawGameParametersEditor(GameDefinition game, ref bool changed) {
        ImGui.TextColored(ColorGold, this.localization.Translate("games_editor_parameters"));
        ImGui.Spacing();

        bool trackBets = game.Parameters.TryGetValue("TrackBets", out var tb) && tb.Equals("true", StringComparison.OrdinalIgnoreCase);
        if (ImGui.Checkbox(this.localization.Translate("games_editor_param_track_bets"), ref trackBets)) {
            if (trackBets) game.Parameters["TrackBets"] = "true";
            else game.Parameters.Remove("TrackBets");
            changed = true;
        }

        ImGui.SameLine();
        bool trackScores = game.Parameters.TryGetValue("TrackScores", out var ts) && ts.Equals("true", StringComparison.OrdinalIgnoreCase);
        if (ImGui.Checkbox(this.localization.Translate("games_editor_param_track_scores"), ref trackScores)) {
            if (trackScores) game.Parameters["TrackScores"] = "true";
            else game.Parameters.Remove("TrackScores");
            changed = true;
        }

        ImGui.Spacing();

        if (ImGui.SmallButton($"+ {this.localization.Translate("games_editor_add_param")}##AddGameParam")) {
            string newKey = GenerateUniqueKey(game.Parameters.Keys, "param");
            game.Parameters[newKey] = string.Empty;
            changed = true;
        }

        var customKeys = game.Parameters.Keys
            .Where(k => !k.Equals("TrackBets", StringComparison.OrdinalIgnoreCase) &&
                        !k.Equals("TrackScores", StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (customKeys.Count == 0) return;

        ImGui.Spacing();
        if (ImGui.BeginTable("GameParametersTable", 3, ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingStretchProp)) {
            ImGui.TableSetupColumn(this.localization.Translate("games_editor_var_key"), ImGuiTableColumnFlags.WidthStretch, 0.42f);
            ImGui.TableSetupColumn(this.localization.Translate("games_editor_var_value"), ImGuiTableColumnFlags.WidthStretch, 0.50f);
            ImGui.TableSetupColumn("##Act", ImGuiTableColumnFlags.WidthFixed, 30f);
            ImGui.TableHeadersRow();

            string? keyToRemove = null;
            for (int i = 0; i < customKeys.Count; i++) {
                string key = customKeys[i];
                string val = game.Parameters[key];
                string editId = $"param_key_{key}";
                string editKey = this.pendingKeyEdits.TryGetValue(editId, out var buffered) ? buffered : key;

                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.SetNextItemWidth(-1f);
                bool enterPressed = ImGui.InputText($"##ParamKey_{i}", ref editKey, 64, ImGuiInputTextFlags.EnterReturnsTrue);
                if (ImGui.IsItemEdited()) {
                    this.pendingKeyEdits[editId] = editKey;
                }
                if (enterPressed || ImGui.IsItemDeactivatedAfterEdit()) {
                    this.pendingKeyEdits.Remove(editId);
                    string trimmed = editKey.Trim();
                    if (!string.IsNullOrWhiteSpace(trimmed) && !trimmed.Equals(key, StringComparison.OrdinalIgnoreCase) && !game.Parameters.ContainsKey(trimmed)) {
                        game.Parameters.Remove(key);
                        game.Parameters[trimmed] = val;
                        changed = true;
                    }
                }

                ImGui.TableNextColumn();
                ImGui.SetNextItemWidth(-1f);
                if (ImGui.InputText($"##ParamVal_{i}", ref val, 256)) {
                    game.Parameters[key] = val;
                    changed = true;
                }

                ImGui.TableNextColumn();
                ImGui.PushFont(UiBuilder.IconFont);
                ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.8f, 0.2f, 0.2f, 1.0f));
                if (ImGui.Button($"{FontAwesomeIcon.Trash.ToIconString()}##DelParam_{i}")) keyToRemove = key;
                ImGui.PopStyleColor();
                ImGui.PopFont();
            }

            ImGui.EndTable();

            if (keyToRemove != null) {
                game.Parameters.Remove(keyToRemove);
                changed = true;
            }
        }
    }

    private void DrawExposedVariablesEditor(GameDefinition game, ref bool changed) {
        ImGui.TextColored(ColorGold, this.localization.Translate("games_editor_exposed_variables"));
        ImGui.SameLine();
        if (ImGui.SmallButton($"+ {this.localization.Translate("games_editor_add_exposed_var")}##AddExposedVar")) {
            game.ExposedVariables.Add(new GameVariableDefinition {
                Key = $"var_{game.ExposedVariables.Count + 1}",
                Label = "New Setting",
                Type = "String"
            });
            changed = true;
        }

        if (game.ExposedVariables.Count == 0) {
            ImGui.TextDisabled(this.localization.Translate("casino_no_variables"));
            return;
        }

        ImGui.Spacing();
        if (ImGui.BeginTable("ExposedVarsTable", 4, ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingStretchProp)) {
            ImGui.TableSetupColumn(this.localization.Translate("games_editor_var_key"), ImGuiTableColumnFlags.WidthStretch, 0.28f);
            ImGui.TableSetupColumn(this.localization.Translate("games_editor_exposed_label"), ImGuiTableColumnFlags.WidthStretch, 0.38f);
            ImGui.TableSetupColumn(this.localization.Translate("games_editor_var_type"), ImGuiTableColumnFlags.WidthFixed, 95f);
            ImGui.TableSetupColumn("##Act", ImGuiTableColumnFlags.WidthFixed, 86f);
            ImGui.TableHeadersRow();

            int removeIdx = -1;
            int moveUpIdx = -1;
            int moveDownIdx = -1;

            for (int i = 0; i < game.ExposedVariables.Count; i++) {
                var def = game.ExposedVariables[i];
                ImGui.PushID($"ExpVar_{i}");
                ImGui.TableNextRow();

                ImGui.TableNextColumn();
                string key = def.Key;
                ImGui.SetNextItemWidth(-1f);
                if (ImGui.InputText("##ExpKey", ref key, 64)) {
                    def.Key = key.Trim();
                    changed = true;
                }

                ImGui.TableNextColumn();
                string label = def.Label;
                ImGui.SetNextItemWidth(-1f);
                if (ImGui.InputText("##ExpLabel", ref label, 128)) {
                    def.Label = label;
                    changed = true;
                }

                ImGui.TableNextColumn();
                ImGui.SetNextItemWidth(-1f);
                if (ImGui.BeginCombo("##ExpType", def.Type)) {
                    for (int t = 0; t < ExposedVarTypes.Length; t++) {
                        string tName = ExposedVarTypes[t];
                        if (ImGui.Selectable(tName, def.Type.Equals(tName, StringComparison.OrdinalIgnoreCase))) {
                            def.Type = tName;
                            changed = true;
                        }
                    }
                    ImGui.EndCombo();
                }

                ImGui.TableNextColumn();
                ImGui.PushFont(UiBuilder.IconFont);
                ImGui.BeginDisabled(i == 0);
                if (ImGui.SmallButton($"{FontAwesomeIcon.ArrowUp.ToIconString()}##ExpUp")) moveUpIdx = i;
                ImGui.EndDisabled();

                ImGui.SameLine();
                ImGui.BeginDisabled(i == game.ExposedVariables.Count - 1);
                if (ImGui.SmallButton($"{FontAwesomeIcon.ArrowDown.ToIconString()}##ExpDown")) moveDownIdx = i;
                ImGui.EndDisabled();

                ImGui.SameLine();
                ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.8f, 0.2f, 0.2f, 1.0f));
                if (ImGui.SmallButton($"{FontAwesomeIcon.Trash.ToIconString()}##ExpDel")) removeIdx = i;
                ImGui.PopStyleColor();
                ImGui.PopFont();

                ImGui.PopID();
            }

            ImGui.EndTable();

            if (moveUpIdx > 0) {
                (game.ExposedVariables[moveUpIdx - 1], game.ExposedVariables[moveUpIdx]) =
                    (game.ExposedVariables[moveUpIdx], game.ExposedVariables[moveUpIdx - 1]);
                changed = true;
            }
            else if (moveDownIdx >= 0 && moveDownIdx < game.ExposedVariables.Count - 1) {
                (game.ExposedVariables[moveDownIdx + 1], game.ExposedVariables[moveDownIdx]) =
                    (game.ExposedVariables[moveDownIdx], game.ExposedVariables[moveDownIdx + 1]);
                changed = true;
            }
            else if (removeIdx >= 0) {
                game.ExposedVariables.RemoveAt(removeIdx);
                changed = true;
            }
        }
    }

    private void DrawInitialVariablesEditor(GameDefinition game, ref bool changed) {
        ImGui.TextColored(ColorGold, this.localization.Translate("games_editor_variables"));
        ImGui.SameLine();
        if (ImGui.SmallButton($"+ {this.localization.Translate("games_editor_add_var")}##AddInitVar")) {
            string newKey = GenerateUniqueKey(game.InitialVariables.Keys, "new_var");
            game.InitialVariables[newKey] = 0L;
            changed = true;
        }

        if (game.InitialVariables.Count == 0) return;

        ImGui.Spacing();
        if (ImGui.BeginTable("VariablesTable", 4, ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingStretchProp)) {
            ImGui.TableSetupColumn(this.localization.Translate("games_editor_var_key"), ImGuiTableColumnFlags.WidthStretch, 0.32f);
            ImGui.TableSetupColumn(this.localization.Translate("games_editor_var_type"), ImGuiTableColumnFlags.WidthFixed, 88f);
            ImGui.TableSetupColumn(this.localization.Translate("games_editor_var_value"), ImGuiTableColumnFlags.WidthStretch, 0.48f);
            ImGui.TableSetupColumn("##Act", ImGuiTableColumnFlags.WidthFixed, 30f);
            ImGui.TableHeadersRow();

            string? keyToRemove = null;
            var keys = game.InitialVariables.Keys.ToList();

            for (int i = 0; i < keys.Count; i++) {
                string key = keys[i];
                object? valObj = game.InitialVariables[key];
                string inferredType = InferValueType(valObj);

                ImGui.PushID($"InitVar_{i}");
                ImGui.TableNextRow();

                // Safe key rename (committed on Enter or focus loss)
                ImGui.TableNextColumn();
                string editId = $"init_key_{key}";
                string editKey = this.pendingKeyEdits.TryGetValue(editId, out var buffered) ? buffered : key;
                ImGui.SetNextItemWidth(-1f);
                bool enterPressed = ImGui.InputText("##VarKey", ref editKey, 64, ImGuiInputTextFlags.EnterReturnsTrue);
                if (ImGui.IsItemEdited()) {
                    this.pendingKeyEdits[editId] = editKey;
                }
                if (enterPressed || ImGui.IsItemDeactivatedAfterEdit()) {
                    this.pendingKeyEdits.Remove(editId);
                    string trimmed = editKey.Trim();
                    if (!string.IsNullOrWhiteSpace(trimmed) && !trimmed.Equals(key, StringComparison.OrdinalIgnoreCase) && !game.InitialVariables.ContainsKey(trimmed)) {
                        game.InitialVariables.Remove(key);
                        game.InitialVariables[trimmed] = valObj ?? string.Empty;
                        changed = true;
                        ImGui.PopID();
                        continue;
                    }
                }

                // Explicit Type selector (preserves Bool / Number / String)
                ImGui.TableNextColumn();
                ImGui.SetNextItemWidth(-1f);
                if (ImGui.BeginCombo("##VarType", inferredType)) {
                    for (int t = 0; t < InitialVarTypes.Length; t++) {
                        string targetType = InitialVarTypes[t];
                        if (ImGui.Selectable(targetType, inferredType == targetType) && targetType != inferredType) {
                            game.InitialVariables[key] = ConvertValueToType(valObj, targetType);
                            valObj = game.InitialVariables[key];
                            inferredType = targetType;
                            changed = true;
                        }
                    }
                    ImGui.EndCombo();
                }

                // Type-appropriate value editor
                ImGui.TableNextColumn();
                if (inferredType == "Bool") {
                    bool bVal = valObj is bool b && b;
                    if (ImGui.Checkbox("##VarBool", ref bVal)) {
                        game.InitialVariables[key] = bVal;
                        changed = true;
                    }
                }
                else if (inferredType == "Number") {
                    string numStr = Convert.ToString(valObj, CultureInfo.InvariantCulture) ?? "0";
                    ImGui.SetNextItemWidth(-1f);
                    if (ImGui.InputText("##VarNum", ref numStr, 64)) {
                        if (long.TryParse(numStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out long lVal)) {
                            game.InitialVariables[key] = lVal >= int.MinValue && lVal <= int.MaxValue ? (object)(int)lVal : lVal;
                            changed = true;
                        }
                        else if (double.TryParse(numStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double dVal)) {
                            game.InitialVariables[key] = dVal;
                            changed = true;
                        }
                    }
                }
                else {
                    string sVal = valObj?.ToString() ?? string.Empty;
                    ImGui.SetNextItemWidth(-1f);
                    if (ImGui.InputText("##VarStr", ref sVal, 512)) {
                        game.InitialVariables[key] = sVal;
                        changed = true;
                    }
                }

                ImGui.TableNextColumn();
                ImGui.PushFont(UiBuilder.IconFont);
                ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.8f, 0.2f, 0.2f, 1.0f));
                if (ImGui.Button($"{FontAwesomeIcon.Trash.ToIconString()}##DelVar")) keyToRemove = key;
                ImGui.PopStyleColor();
                ImGui.PopFont();

                ImGui.PopID();
            }

            ImGui.EndTable();

            if (keyToRemove != null) {
                game.InitialVariables.Remove(keyToRemove);
                changed = true;
            }
        }
    }

    private void DrawTransferTab(GameDefinition game, ref bool changed) {
        ImGui.TextColored(ColorGold, this.localization.Translate("games_editor_nav_transfer"));
        ImGui.Spacing();

        if (ImGui.Button(this.localization.Translate("games_editor_export"), new Vector2(280f, 32f))) {
            var base64 = this.serializerService.ToBase64Export(game);
            ImGui.SetClipboardText(base64);
            this.statusIsError = false;
            this.statusMessage = this.localization.Translate("games_editor_export_success");
        }

        ImGui.Spacing();

        if (ImGui.Button(this.localization.Translate("games_editor_import"), new Vector2(280f, 32f))) {
            try {
                var base64 = ImGui.GetClipboardText();
                var importedGame = this.serializerService.FromBase64Import(base64);
                if (importedGame != null) {
                    importedGame.Id = Guid.NewGuid();
                    NormalizeInitialVariables(importedGame);
                    this.selectedGame = importedGame;
                    this.pendingKeyEdits.Clear();
                    this.stageEditor.ResetTransientState();
                    changed = true;
                    this.statusIsError = false;
                    this.statusMessage = this.localization.Translate("games_editor_import_success");
                }
                else {
                    this.statusIsError = true;
                    this.statusMessage = this.localization.Translate("games_editor_import_error");
                }
            }
            catch {
                this.statusIsError = true;
                this.statusMessage = this.localization.Translate("games_editor_import_error");
            }
        }
    }

    private static void NormalizeInitialVariables(GameDefinition game) {
        var keys = game.InitialVariables.Keys.ToList();
        for (int i = 0; i < keys.Count; i++) {
            string key = keys[i];
            if (game.InitialVariables[key] is JsonElement elem) {
                game.InitialVariables[key] = elem.ValueKind switch {
                    JsonValueKind.True => true,
                    JsonValueKind.False => false,
                    JsonValueKind.Number when elem.TryGetInt32(out int iv) => iv,
                    JsonValueKind.Number when elem.TryGetInt64(out long lv) => lv,
                    JsonValueKind.Number when elem.TryGetDouble(out double dv) => dv,
                    JsonValueKind.String => elem.GetString() ?? string.Empty,
                    _ => elem.ToString()
                };
            }
        }
    }

    private static string InferValueType(object? value) {
        return value switch {
            bool => "Bool",
            int or long or uint or ulong or float or double or decimal => "Number",
            _ => "String"
        };
    }

    private static object ConvertValueToType(object? value, string targetType) {
        string raw = value?.ToString() ?? string.Empty;
        return targetType switch {
            "Bool" => bool.TryParse(raw, out bool b) && b,
            "Number" => long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out long l)
                ? (l >= int.MinValue && l <= int.MaxValue ? (object)(int)l : l)
                : 0,
            _ => raw
        };
    }

    private static string GenerateUniqueKey(IEnumerable<string> existingKeys, string prefix) {
        var set = new HashSet<string>(existingKeys, StringComparer.OrdinalIgnoreCase);
        int idx = set.Count + 1;
        while (set.Contains($"{prefix}_{idx}")) idx++;
        return $"{prefix}_{idx}";
    }

    private static bool HasDuplicateOrEmptyStageIds(GameDefinition game) {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < game.Stages.Count; i++) {
            string id = game.Stages[i].Id;
            if (string.IsNullOrWhiteSpace(id) || !seen.Add(id)) return true;
        }
        return false;
    }
}