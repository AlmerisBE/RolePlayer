namespace RolePlayer.UI.EmoteBrowser.Components;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using RolePlayer.Core.Configuration.Contracts;
using RolePlayer.Core.Configuration.Models;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.Core.Emotes.Models;
using RolePlayer.Core.Macros.Contracts;
using RolePlayer.Core.MetaData.Contracts;
using RolePlayer.UI.EmoteBrowser.Contracts;
using RolePlayer.UI.Input.Components;
using RolePlayer.UI.Input.Contracts;
using RolePlayer.UI.Localization.Contracts;
using System;
using System.Collections.Generic;
using System.Numerics;

public class EmoteDetailsPanel {
    private static readonly string CloseIcon = FontAwesomeIcon.Times.ToIconString();
    private static readonly string CloseButtonLabel = $"{CloseIcon}##CloseDetails";

    private IEmoteSelectionState selectionState;
    private IEmoteDebugService debugService;
    private IEmoteExecutionService executionService;
    private ITagManagementService tagManagementService;
    private IGroupManagementService groupManagementService;
    private IConfigurationService configurationService;
    private IContextManagementService contextService;
    private ILocalizationService localization;
    private IMacroManagementService macroService;
    private IHotkeyService hotkeyService;
    private HotkeyAssignerModal hotkeyAssignerModal;

    private readonly List<string> currentTagsBuffer = new();
    private readonly HashSet<string> currentTagsSet = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> availableTagsBuffer = new();

    private EnrichedEmote? cachedEmoteRef;
    private uint cachedEmoteId;
    private bool cachedIsUnlocked;
    private string? cachedModName;
    private string? cachedUnlockRequirement;
    private string? cachedCategoryTemplate;

    private string cachedIdLabel = string.Empty;
    private string cachedCategoryText = string.Empty;
    private string cachedUnlockedText = string.Empty;
    private string cachedUnlockSourceText = string.Empty;
    private string cachedModifiedByText = string.Empty;

    private KeyCombination? cachedHotkey;
    private string? cachedHotkeyTemplate;
    private string cachedHotkeyText = string.Empty;

    public EmoteDetailsPanel(
        IEmoteSelectionState selectionState,
        IEmoteDebugService debugService,
        IEmoteExecutionService executionService,
        ITagManagementService tagManagementService,
        IGroupManagementService groupManagementService,
        IConfigurationService configurationService,
        IContextManagementService contextService,
        ILocalizationService localization,
        IMacroManagementService macroService,
        IHotkeyService hotkeyService,
        HotkeyAssignerModal hotkeyAssignerModal) {

        this.selectionState = selectionState;
        this.debugService = debugService;
        this.executionService = executionService;
        this.tagManagementService = tagManagementService;
        this.groupManagementService = groupManagementService;
        this.configurationService = configurationService;
        this.contextService = contextService;
        this.localization = localization;
        this.macroService = macroService;
        this.hotkeyService = hotkeyService;
        this.hotkeyAssignerModal = hotkeyAssignerModal;
    }

    public void Draw() {
        var emote = this.selectionState.SelectedEmote;
        if (emote == null) return;

        this.EnsureEmoteDisplayCache(emote);

        ImGui.PushFont(UiBuilder.IconFont);
        var closeBtnWidth = ImGui.CalcTextSize(CloseIcon).X + ImGui.GetStyle().FramePadding.X * 2;
        ImGui.PopFont();

        if (ImGui.BeginTable("HeaderTable", 2)) {
            ImGui.TableSetupColumn("Title", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("CloseBtn", ImGuiTableColumnFlags.WidthFixed, closeBtnWidth);

            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            ImGui.SetWindowFontScale(1.3f);
            ImGui.TextUnformatted(emote.Name);
            ImGui.SetWindowFontScale(1.0f);
            ImGui.TextDisabled(this.cachedIdLabel);

            ImGui.TableNextColumn();
            ImGui.PushFont(UiBuilder.IconFont);
            if (ImGui.Button(CloseButtonLabel)) {
                this.selectionState.SelectedEmote = null;
                ImGui.PopFont();
                ImGui.EndTable();
                return;
            }
            ImGui.PopFont();

            ImGui.EndTable();
        }

        ImGui.Separator();

        if (ImGui.BeginChild("EmoteDetailsScrollArea")) {
            ImGui.Spacing();

            if (!string.IsNullOrEmpty(this.cachedCategoryText)) ImGui.TextUnformatted(this.cachedCategoryText);

            ImGui.TextUnformatted(this.cachedUnlockedText);

            if (!string.IsNullOrEmpty(this.cachedUnlockSourceText)) {
                ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.7f, 0.7f, 0.7f, 1.0f));
                ImGui.TextWrapped(this.cachedUnlockSourceText);
                ImGui.PopStyleColor();
            }

            if (!string.IsNullOrEmpty(this.cachedModifiedByText))
                ImGui.TextColored(new Vector4(0.2f, 0.8f, 0.2f, 1.0f), this.cachedModifiedByText);

            ImGui.Spacing();

            if (ImGui.BeginTable("CommandsTable", 2, ImGuiTableFlags.BordersInnerH)) {
                ImGui.TableSetupColumn("Lang", ImGuiTableColumnFlags.WidthFixed, 70f);
                ImGui.TableSetupColumn("Cmd", ImGuiTableColumnFlags.WidthStretch);

                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.TextDisabled(this.localization.Translate("browser_details_command"));
                ImGui.TableNextColumn();
                ImGui.TextUnformatted(emote.LocalizedCommand);

                if (!string.IsNullOrEmpty(emote.EnglishCommand) && emote.EnglishCommand != emote.LocalizedCommand) {
                    ImGui.TableNextRow();
                    ImGui.TableNextColumn();
                    ImGui.TextDisabled(this.localization.Translate("browser_details_english"));
                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted(emote.EnglishCommand);
                }
                ImGui.EndTable();
            }

            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();

            if (emote.IsUnlocked) {
                if (ImGui.Button(this.localization.Translate("browser_details_execute"), new Vector2(-1, 30)))
                    this.executionService.ExecuteEmote(emote.Id);

                ImGui.Spacing();

                ImGui.SetNextItemWidth(-1f);
                if (ImGui.BeginCombo("##AppendToMacroCombo", this.localization.Translate("browser_ctx_append_macro"))) {
                    bool hasAnyUnlocked = false;
                    foreach (var m in this.macroService.GetMacros()) {
                        if (m.IsLocked) continue;
                        hasAnyUnlocked = true;
                        if (ImGui.Selectable(m.Name)) this.macroService.AppendToMacro(m.Id, emote.LocalizedCommand);
                    }

                    if (!hasAnyUnlocked)
                        ImGui.Selectable(this.localization.Translate("browser_ctx_no_unlocked_macros"), false, ImGuiSelectableFlags.Disabled);

                    ImGui.EndCombo();
                }
            }
            else {
                ImGui.TextDisabled(this.localization.Translate("browser_details_not_unlocked"));
            }

            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();

            var currentHotkey = this.hotkeyService.GetAssignedKeyForEmote(emote.Id);

            if (currentHotkey != null) {
                ImGui.TextUnformatted(this.GetFormattedHotkeyText(currentHotkey));

                if (ImGui.Button(this.localization.Translate("hotkey_assign_title")))
                    this.hotkeyAssignerModal.Open(new ActionReference { Type = ActionType.Emote, EmoteId = emote.Id });

                ImGui.SameLine();
                if (ImGui.Button(this.localization.Translate("hotkey_remove")))
                    this.hotkeyService.UnregisterHotkey(currentHotkey);
            }
            else {
                ImGui.TextDisabled(this.localization.Translate("hotkey_none"));
                if (ImGui.Button(this.localization.Translate("hotkey_assign_title")))
                    this.hotkeyAssignerModal.Open(new ActionReference { Type = ActionType.Emote, EmoteId = emote.Id });
            }

            this.hotkeyAssignerModal.Draw();

            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();

            this.DrawStaticHotbarAssignment(emote.Id);

            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();

            this.DrawGroupManagement(emote.Id);

            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();

            this.DrawTagManagement(emote.Id);

            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();

            if (ImGui.Button(this.localization.Translate("browser_details_debug"), new Vector2(-1, 0)))
                this.debugService.LogEmoteDetails(emote.Id);
        }
        ImGui.EndChild();
    }

    private void EnsureEmoteDisplayCache(EnrichedEmote emote) {
        string currentCategoryTemplate = this.localization.Translate("browser_details_category");

        bool isSameSnapshot = ReferenceEquals(this.cachedEmoteRef, emote) &&
                              this.cachedEmoteId == emote.Id &&
                              this.cachedIsUnlocked == emote.IsUnlocked &&
                              string.Equals(this.cachedModName, emote.ModName, StringComparison.Ordinal) &&
                              string.Equals(this.cachedUnlockRequirement, emote.UnlockRequirement, StringComparison.Ordinal) &&
                              string.Equals(this.cachedCategoryTemplate, currentCategoryTemplate, StringComparison.Ordinal);

        if (isSameSnapshot) return;

        this.cachedEmoteRef = emote;
        this.cachedEmoteId = emote.Id;
        this.cachedIsUnlocked = emote.IsUnlocked;
        this.cachedModName = emote.ModName;
        this.cachedUnlockRequirement = emote.UnlockRequirement;
        this.cachedCategoryTemplate = currentCategoryTemplate;

        this.cachedIdLabel = $"ID: {emote.Id}";
        this.cachedCategoryText = !string.IsNullOrEmpty(emote.Category)
            ? this.localization.Translate("browser_details_category", emote.Category)
            : string.Empty;

        string unlockedYesNo = emote.IsUnlocked
            ? this.localization.Translate("browser_details_yes")
            : this.localization.Translate("browser_details_no");
        this.cachedUnlockedText = this.localization.Translate("browser_details_unlocked", unlockedYesNo);

        this.cachedUnlockSourceText = emote.IsUnlockable && !string.IsNullOrEmpty(emote.UnlockRequirement)
            ? this.localization.Translate("browser_details_unlock_source", emote.UnlockRequirement)
            : string.Empty;

        this.cachedModifiedByText = emote.IsModded && !string.IsNullOrEmpty(emote.ModName)
            ? this.localization.Translate("browser_details_modified_by", emote.ModName)
            : string.Empty;
    }

    private string GetFormattedHotkeyText(KeyCombination hotkey) {
        string currentTemplate = this.localization.Translate("hotkey_current");
        if (hotkey.Equals(this.cachedHotkey) && string.Equals(this.cachedHotkeyTemplate, currentTemplate, StringComparison.Ordinal))
            return this.cachedHotkeyText;

        this.cachedHotkey = hotkey;
        this.cachedHotkeyTemplate = currentTemplate;
        this.cachedHotkeyText = this.localization.Translate("hotkey_current", hotkey.ToString());
        return this.cachedHotkeyText;
    }

    private void DrawStaticHotbarAssignment(uint emoteId) {
        ImGui.TextDisabled(this.localization.Translate("browser_details_static_hotbars"));

        var context = this.contextService.GetCurrentContext();
        bool hasAnyManualHotbar = false;
        bool hotbarChanged = false;

        for (int i = 0; i < context.Hotbars.Count; i++) {
            var hotbar = context.Hotbars[i];
            if (hotbar.PopulationMode != HotbarPopulationMode.Manual) continue;
            hasAnyManualHotbar = true;

            bool isInHotbar = hotbar.ManualEmoteIds.Contains(emoteId);
            ImGui.PushID(i);
            if (ImGui.Checkbox(hotbar.Name, ref isInHotbar)) {
                if (isInHotbar) hotbar.ManualEmoteIds.Add(emoteId);
                else hotbar.ManualEmoteIds.Remove(emoteId);

                hotbarChanged = true;
            }
            ImGui.PopID();
        }

        if (!hasAnyManualHotbar) {
            ImGui.TextDisabled(this.localization.Translate("browser_details_no_manual_hotbars"));
            return;
        }

        if (hotbarChanged) {
            this.configurationService.Save();
            this.contextService.NotifyHotbarsChanged();
        }
    }

    private void DrawGroupManagement(uint emoteId) {
        ImGui.TextDisabled(this.localization.Translate("browser_details_group_assignment"));
        var currentGroup = this.groupManagementService.GetGroupForEmote(emoteId);
        var previewValue = string.IsNullOrEmpty(currentGroup) ? this.localization.Translate("browser_none") : currentGroup;

        string? groupToAssign = null;
        bool removeGroup = false;

        if (ImGui.BeginTable("GroupTable", 1, ImGuiTableFlags.None)) {
            ImGui.TableSetupColumn("Combo", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableNextRow();
            ImGui.TableNextColumn();

            ImGui.SetNextItemWidth(-1f);
            if (ImGui.BeginCombo("##GroupCombo", previewValue)) {
                if (ImGui.Selectable(this.localization.Translate("browser_none"), string.IsNullOrEmpty(currentGroup)))
                    removeGroup = true;

                foreach (var group in this.groupManagementService.GetGroups()) {
                    var isSelected = group.Name == currentGroup;
                    if (ImGui.Selectable(group.Name, isSelected)) groupToAssign = group.Name;
                    if (isSelected) ImGui.SetItemDefaultFocus();
                }
                ImGui.EndCombo();
            }
            ImGui.EndTable();
        }

        if (removeGroup) this.groupManagementService.RemoveEmoteFromGroup(emoteId);
        else if (groupToAssign != null) this.groupManagementService.AssignEmoteToGroup(emoteId, groupToAssign);
    }

    private void DrawTagManagement(uint emoteId) {
        ImGui.TextDisabled(this.localization.Translate("browser_details_assigned_tags"));

        this.currentTagsBuffer.Clear();
        this.currentTagsSet.Clear();
        foreach (var tag in this.tagManagementService.GetTagsForEmote(emoteId)) {
            this.currentTagsBuffer.Add(tag);
            this.currentTagsSet.Add(tag);
        }

        string? tagToRemove = null;
        string removeLabel = this.localization.Translate("browser_details_remove");

        if (ImGui.BeginTable("TagsTable", 2, ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.RowBg)) {
            ImGui.TableSetupColumn(this.localization.Translate("browser_col_tag"), ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn(this.localization.Translate("browser_col_action"), ImGuiTableColumnFlags.WidthFixed, 60f);

            if (this.currentTagsBuffer.Count == 0) {
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.TextDisabled(this.localization.Translate("browser_details_no_assigned_tags"));
                ImGui.TableNextColumn();
            }

            for (int i = 0; i < this.currentTagsBuffer.Count; i++) {
                string tag = this.currentTagsBuffer[i];
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted(tag);

                ImGui.TableNextColumn();
                ImGui.PushID(i);
                if (ImGui.Button(removeLabel, new Vector2(-1f, 0))) tagToRemove = tag;
                ImGui.PopID();
            }
            ImGui.EndTable();
        }

        if (tagToRemove != null) this.tagManagementService.RemoveTagFromEmote(emoteId, tagToRemove);

        ImGui.Spacing();

        this.availableTagsBuffer.Clear();
        foreach (var tag in this.tagManagementService.GetAvailableTags()) {
            if (!this.currentTagsSet.Contains(tag)) this.availableTagsBuffer.Add(tag);
        }

        string? tagToAdd = null;

        if (ImGui.BeginTable("AddTagTable", 1, ImGuiTableFlags.None)) {
            ImGui.TableSetupColumn("Combo", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableNextRow();
            ImGui.TableNextColumn();

            ImGui.SetNextItemWidth(-1f);
            if (this.availableTagsBuffer.Count > 0) {
                if (ImGui.BeginCombo("##addTagCombo", this.localization.Translate("browser_details_select_tag"))) {
                    for (int i = 0; i < this.availableTagsBuffer.Count; i++) {
                        string tag = this.availableTagsBuffer[i];
                        if (ImGui.Selectable(tag)) tagToAdd = tag;
                    }
                    ImGui.EndCombo();
                }
            }
            else {
                ImGui.BeginDisabled();
                if (ImGui.BeginCombo("##addTagCombo", this.localization.Translate("browser_details_no_available_tags")))
                    ImGui.EndCombo();
                ImGui.EndDisabled();
            }
            ImGui.EndTable();
        }

        if (tagToAdd != null) this.tagManagementService.AddTagToEmote(emoteId, tagToAdd);
    }
}