namespace RolePlayer.UI.MainWindow.Tabs.SubTabs;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Plugin.Services;
using RolePlayer.Core.Configuration.Contracts;
using RolePlayer.Core.Configuration.Models;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.UI.Hotbar.Contracts;
using RolePlayer.UI.Hotbar.Models;
using RolePlayer.UI.Localization.Contracts;
using RolePlayer.UI.MainWindow.Components;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

public class HotbarConfigSubTab : IDisposable {
    private IConfigurationService configService;
    private IContextManagementService contextService;
    private IEmoteCache emoteCache;
    private IHotbarResolverService hotbarResolver;
    private ITextureProvider textureProvider;
    private ILocalizationService localization;
    private HotbarPreviewComponent previewComponent;

    private HotbarConfig? selectedHotbar;
    private HotbarConfig? hotbarToDelete;
    private bool isDeleteDialogOpen = false;

    private Dictionary<Guid, List<ResolvedHotbarItem>> resolvedCache = new();
    private List<string> cachedCategories = new();
    private bool categoriesDirty = true;

    public bool IsSidePanelOpen => this.selectedHotbar != null;

    public HotbarConfigSubTab(
        IConfigurationService configService,
        IContextManagementService contextService,
        IEmoteCache emoteCache,
        IHotbarResolverService hotbarResolver,
        ITextureProvider textureProvider,
        ILocalizationService localization,
        HotbarPreviewComponent previewComponent) {

        this.configService = configService;
        this.contextService = contextService;
        this.emoteCache = emoteCache;
        this.hotbarResolver = hotbarResolver;
        this.textureProvider = textureProvider;
        this.localization = localization;
        this.previewComponent = previewComponent;

        this.emoteCache.CacheUpdated += this.OnCacheOrContextInvalidated;
        this.contextService.ContextChanged += this.OnContextSwitched;
        this.contextService.HotbarsChanged += this.InvalidateResolvedHotbars;
    }

    private void OnCacheOrContextInvalidated() {
        this.categoriesDirty = true;
        this.resolvedCache.Clear();
    }

    private void OnContextSwitched() {
        this.selectedHotbar = null;
        this.resolvedCache.Clear();
    }

    private void InvalidateResolvedHotbars() {
        this.resolvedCache.Clear();
    }

    private IReadOnlyList<ResolvedHotbarItem> GetResolvedItems(HotbarConfig hotbar) {
        if (this.resolvedCache.TryGetValue(hotbar.Id, out var items)) return items;

        var resolved = this.hotbarResolver.ResolveItemsForHotbar(hotbar, this.emoteCache.GetCachedEmotes());
        this.resolvedCache[hotbar.Id] = resolved;
        return resolved;
    }

    private List<string> GetCachedCategories() {
        if (!this.categoriesDirty) return this.cachedCategories;

        this.cachedCategories = this.emoteCache.GetCachedEmotes()
            .Select(e => e.Category)
            .Where(c => !string.IsNullOrEmpty(c))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
            .ToList();
        this.categoriesDirty = false;
        return this.cachedCategories;
    }

    public void Draw() {
        var context = this.contextService.GetCurrentContext();

        ImGui.Text(this.localization.Translate("config_hb_manage"));
        ImGui.Separator();
        ImGui.Spacing();

        ImGui.PushFont(UiBuilder.IconFont);
        bool addClicked = ImGui.Button(FontAwesomeIcon.Plus.ToIconString());
        ImGui.PopFont();

        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        ImGui.Text(this.localization.Translate("config_hb_create"));

        if (addClicked) {
            var newHotbar = new HotbarConfig { Name = $"Hotbar {context.Hotbars.Count + 1}" };
            context.Hotbars.Add(newHotbar);
            this.selectedHotbar = newHotbar;
            this.configService.Save();
            this.contextService.NotifyHotbarsChanged();
        }

        ImGui.Spacing();

        if (context.Hotbars.Count == 0) {
            ImGui.TextDisabled(this.localization.Translate("config_hb_no_hotbars"));
            return;
        }

        if (ImGui.BeginTable("HotbarsListTable", 3, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit)) {
            ImGui.TableSetupColumn(this.localization.Translate("config_common_name"), ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn(this.localization.Translate("config_hb_table_type"), ImGuiTableColumnFlags.WidthFixed, 100f);
            ImGui.TableSetupColumn(this.localization.Translate("config_hb_table_emotes"), ImGuiTableColumnFlags.WidthFixed, 60f);
            ImGui.TableHeadersRow();

            foreach (var hotbar in context.Hotbars) {
                ImGui.TableNextRow(ImGuiTableRowFlags.None, 28f);

                bool isSelected = this.selectedHotbar?.Id == hotbar.Id;

                ImGui.TableNextColumn();
                ImGui.PushStyleVar(ImGuiStyleVar.SelectableTextAlign, new Vector2(0.0f, 0.5f));

                float selectableHeight = 28f - (ImGui.GetStyle().CellPadding.Y * 2);

                if (ImGui.Selectable($"{hotbar.Name}##sel_{hotbar.Id}", isSelected, ImGuiSelectableFlags.SpanAllColumns | ImGuiSelectableFlags.AllowItemOverlap, new Vector2(0, selectableHeight)))
                    this.selectedHotbar = isSelected ? null : hotbar;

                ImGui.PopStyleVar();

                ImGui.TableNextColumn();
                ImGui.AlignTextToFramePadding();
                string popModeStr = hotbar.PopulationMode == HotbarPopulationMode.Manual ? this.localization.Translate("config_hb_pop_manual") : this.localization.Translate("config_hb_pop_dynamic");
                ImGui.TextUnformatted(popModeStr);

                ImGui.TableNextColumn();
                ImGui.AlignTextToFramePadding();
                int count = this.GetResolvedItems(hotbar).Count;
                ImGui.Text(count.ToString());
            }
            ImGui.EndTable();
        }
    }

    public void DrawSidePanel() {
        if (this.selectedHotbar == null) return;

        var context = this.contextService.GetCurrentContext();
        bool configChanged = false;

        string closeIcon = FontAwesomeIcon.Times.ToIconString();
        ImGui.PushFont(UiBuilder.IconFont);
        var closeBtnWidth = ImGui.CalcTextSize(closeIcon).X + ImGui.GetStyle().FramePadding.X * 2;
        ImGui.PopFont();

        if (ImGui.BeginTable("HotbarSettingsHeaderTable", 2)) {
            ImGui.TableSetupColumn("Title", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("CloseBtn", ImGuiTableColumnFlags.WidthFixed, closeBtnWidth);

            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            ImGui.SetWindowFontScale(1.3f);

            string title = string.IsNullOrWhiteSpace(this.selectedHotbar.Name) ? this.localization.Translate("config_hb_settings") : this.selectedHotbar.Name;
            ImGui.TextUnformatted(title);
            ImGui.SetWindowFontScale(1.0f);

            ImGui.TableNextColumn();
            ImGui.PushFont(UiBuilder.IconFont);
            if (ImGui.Button($"{closeIcon}##CloseHotbarDetails")) {
                this.selectedHotbar = null;
                ImGui.PopFont();
                ImGui.EndTable();
                return;
            }
            ImGui.PopFont();

            ImGui.EndTable();
        }

        ImGui.Separator();

        if (ImGui.BeginChild("HotbarSettingsScrollArea")) {
            ImGui.Spacing();

            var eyeIcon = this.selectedHotbar.IsVisible ? FontAwesomeIcon.Eye.ToIconString() : FontAwesomeIcon.EyeSlash.ToIconString();
            ImGui.PushFont(UiBuilder.IconFont);
            bool toggleVis = ImGui.Button(eyeIcon);
            ImGui.PopFont();

            if (toggleVis) {
                this.selectedHotbar.IsVisible = !this.selectedHotbar.IsVisible;
                configChanged = true;
            }
            if (ImGui.IsItemHovered()) ImGui.SetTooltip(this.localization.Translate("config_hb_tooltip_vis"));

            ImGui.SameLine();

            var lockIcon = this.selectedHotbar.IsLocked ? FontAwesomeIcon.Lock.ToIconString() : FontAwesomeIcon.Unlock.ToIconString();
            ImGui.PushFont(UiBuilder.IconFont);
            bool toggleLock = ImGui.Button(lockIcon);
            ImGui.PopFont();

            if (toggleLock) {
                this.selectedHotbar.IsLocked = !this.selectedHotbar.IsLocked;
                configChanged = true;
            }
            if (ImGui.IsItemHovered()) ImGui.SetTooltip(this.localization.Translate("config_hb_tooltip_lock"));

            ImGui.SameLine();
            ImGui.SetCursorPosX(ImGui.GetWindowContentRegionMax().X - 30f);

            ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.8f, 0.2f, 0.2f, 1.0f));
            ImGui.PushFont(UiBuilder.IconFont);
            bool doDelete = ImGui.Button(FontAwesomeIcon.Trash.ToIconString());
            ImGui.PopFont();
            ImGui.PopStyleColor();

            if (doDelete) {
                this.hotbarToDelete = this.selectedHotbar;
                this.isDeleteDialogOpen = true;
            }
            if (ImGui.IsItemHovered()) ImGui.SetTooltip(this.localization.Translate("config_hb_tooltip_del"));

            ImGui.Spacing();

            ImGui.TextDisabled(this.localization.Translate("config_hb_auto_hide"));

            bool hideCombat = this.selectedHotbar.HideInCombat;
            if (ImGui.Checkbox($"{this.localization.Translate("config_hb_combat")}##hideCombat", ref hideCombat)) {
                this.selectedHotbar.HideInCombat = hideCombat;
                configChanged = true;
            }

            ImGui.SameLine();

            bool hideDuty = this.selectedHotbar.HideInDuty;
            if (ImGui.Checkbox($"{this.localization.Translate("config_hb_duty")}##hideDuty", ref hideDuty)) {
                this.selectedHotbar.HideInDuty = hideDuty;
                configChanged = true;
            }

            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();

            string name = this.selectedHotbar.Name;
            if (ImGui.InputText(this.localization.Translate("config_common_name"), ref name, 64)) {
                this.selectedHotbar.Name = name;
                configChanged = true;
            }

            ImGui.TextDisabled(this.localization.Translate("config_hb_button_count"));
            int currentCount = this.selectedHotbar.ButtonCount;

            if (ImGui.RadioButton("12", currentCount == 12)) {
                this.selectedHotbar.ButtonCount = 12;
                if (!this.IsLayoutValidForCount(this.selectedHotbar.Layout, 12)) this.selectedHotbar.Layout = HotbarLayout.Grid12x1;
                configChanged = true;
            }
            ImGui.SameLine();
            if (ImGui.RadioButton("16", currentCount == 16)) {
                this.selectedHotbar.ButtonCount = 16;
                if (!this.IsLayoutValidForCount(this.selectedHotbar.Layout, 16)) this.selectedHotbar.Layout = HotbarLayout.Grid16x1;
                configChanged = true;
            }
            ImGui.SameLine();
            if (ImGui.RadioButton("36", currentCount == 36)) {
                this.selectedHotbar.ButtonCount = 36;
                if (!this.IsLayoutValidForCount(this.selectedHotbar.Layout, 36)) this.selectedHotbar.Layout = HotbarLayout.Grid6x6;
                configChanged = true;
            }

            if (ImGui.BeginCombo(this.localization.Translate("config_hb_layout"), this.selectedHotbar.Layout.ToString())) {
                foreach (HotbarLayout layout in Enum.GetValues(typeof(HotbarLayout))) {
                    if (!this.IsLayoutValidForCount(layout, this.selectedHotbar.ButtonCount)) continue;

                    if (ImGui.Selectable(layout.ToString(), this.selectedHotbar.Layout == layout)) {
                        this.selectedHotbar.Layout = layout;
                        configChanged = true;
                    }
                }
                ImGui.EndCombo();
            }

            if (ImGui.BeginCombo(this.localization.Translate("config_hb_fill_dir"), this.localization.Translate($"config_hb_fill_{this.selectedHotbar.FillDirection.ToString().ToLowerInvariant()}"))) {
                foreach (HotbarFillDirection direction in Enum.GetValues(typeof(HotbarFillDirection))) {
                    if (ImGui.Selectable(this.localization.Translate($"config_hb_fill_{direction.ToString().ToLowerInvariant()}"), this.selectedHotbar.FillDirection == direction)) {
                        this.selectedHotbar.FillDirection = direction;
                        configChanged = true;
                    }
                }
                ImGui.EndCombo();
            }

            if (ImGui.BeginCombo(this.localization.Translate("config_hb_anchor"), this.selectedHotbar.Anchor.ToString())) {
                foreach (HotbarAnchor anchor in Enum.GetValues(typeof(HotbarAnchor))) {
                    if (ImGui.Selectable(anchor.ToString(), this.selectedHotbar.Anchor == anchor)) {
                        this.selectedHotbar.Anchor = anchor;
                        this.selectedHotbar.PositionInitialized = false;
                        configChanged = true;
                    }
                }
                ImGui.EndCombo();
            }

            string currentPopModeStr = this.selectedHotbar.PopulationMode == HotbarPopulationMode.Manual ? this.localization.Translate("config_hb_pop_manual") : this.localization.Translate("config_hb_pop_dynamic");

            if (ImGui.BeginCombo(this.localization.Translate("config_hb_pop_mode"), currentPopModeStr)) {
                foreach (HotbarPopulationMode mode in Enum.GetValues(typeof(HotbarPopulationMode))) {
                    string modeStr = mode == HotbarPopulationMode.Manual ? this.localization.Translate("config_hb_pop_manual") : this.localization.Translate("config_hb_pop_dynamic");

                    if (ImGui.Selectable(modeStr, this.selectedHotbar.PopulationMode == mode)) {
                        this.selectedHotbar.PopulationMode = mode;
                        configChanged = true;
                    }
                }
                ImGui.EndCombo();
            }

            ImGui.Spacing();
            float scalePercent = this.selectedHotbar.Scale * 100f;

            if (ImGui.SliderFloat(this.localization.Translate("config_hb_scale"), ref scalePercent, 50f, 125f, "%.0f%%")) {
                this.selectedHotbar.Scale = scalePercent / 100f;
                configChanged = true;
            }

            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();

            if (this.selectedHotbar.PopulationMode == HotbarPopulationMode.Dynamic) {
                ImGui.Text(this.localization.Translate("config_hb_dyn_filters"));

                ImGui.SetNextItemWidth(120f);
                if (ImGui.BeginCombo("##TargetTypeCombo", this.localization.Translate($"config_hb_target_{this.selectedHotbar.TargetType.ToString().ToLowerInvariant()}"))) {
                    foreach (HotbarTargetType type in Enum.GetValues(typeof(HotbarTargetType))) {
                        if (ImGui.Selectable(this.localization.Translate($"config_hb_target_{type.ToString().ToLowerInvariant()}"), this.selectedHotbar.TargetType == type)) {
                            this.selectedHotbar.TargetType = type;
                            configChanged = true;
                        }
                    }
                    ImGui.EndCombo();
                }
                ImGui.SameLine();

                string searchQuery = this.selectedHotbar.SearchQuery;
                ImGui.SetNextItemWidth(-1f);
                if (ImGui.InputTextWithHint("##HotbarSearch", this.localization.Translate("config_hb_search"), ref searchQuery, 128)) {
                    this.selectedHotbar.SearchQuery = searchQuery;
                    configChanged = true;
                }

                bool moddedOnly = this.selectedHotbar.ShowModdedOnly;
                if (ImGui.Checkbox(this.localization.Translate("config_hb_modded_only"), ref moddedOnly)) {
                    this.selectedHotbar.ShowModdedOnly = moddedOnly;
                    configChanged = true;
                }

                ImGui.Spacing();

                this.DrawMultiSelectCombo(this.localization.Translate("config_common_categories"), this.GetCachedCategories(), this.selectedHotbar.SelectedCategories, ref configChanged);

                var groups = context.EmoteGroups.Select(g => g.Name).ToList();
                this.DrawMultiSelectCombo(this.localization.Translate("config_common_groups"), groups, this.selectedHotbar.SelectedGroups, ref configChanged);

                var tags = context.AvailableTags.ToList();
                this.DrawMultiSelectCombo(this.localization.Translate("config_common_tags"), tags, this.selectedHotbar.SelectedTags, ref configChanged);
            }
            else {
                ImGui.Text(this.localization.Translate("config_hb_manual_pop"));
                ImGui.TextDisabled(this.localization.Translate("config_hb_manual_desc"));
            }

            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();

            if (configChanged) this.resolvedCache.Remove(this.selectedHotbar.Id);
            var resolvedItems = this.GetResolvedItems(this.selectedHotbar);

            ImGui.TextColored(new Vector4(0.7f, 0.7f, 0.7f, 1.0f), this.localization.Translate("config_hb_preview", resolvedItems.Count));

            if (this.selectedHotbar.CustomOrder.Count > 0) {
                ImGui.SameLine();
                ImGui.SetCursorPosX(ImGui.GetWindowContentRegionMax().X - ImGui.CalcTextSize(FontAwesomeIcon.Undo.ToIconString()).X - (ImGui.GetStyle().FramePadding.X * 2));

                ImGui.PushFont(UiBuilder.IconFont);
                if (ImGui.Button($"{FontAwesomeIcon.Undo.ToIconString()}##ResetOrder")) {
                    this.selectedHotbar.CustomOrder.Clear();
                    configChanged = true;
                }
                ImGui.PopFont();
                if (ImGui.IsItemHovered()) ImGui.SetTooltip(this.localization.Translate("config_hb_reset_order"));
            }

            ImGui.PushStyleColor(ImGuiCol.Text, ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled]);
            ImGui.TextWrapped(this.localization.Translate("config_hb_drag_drop_hint"));
            ImGui.PopStyleColor();

            ImGui.Spacing();

            this.previewComponent.Draw(this.selectedHotbar, resolvedItems);
        }
        ImGui.EndChild();

        if (configChanged) {
            this.configService.Save();
            this.contextService.NotifyHotbarsChanged();
        }

        this.DrawDeleteConfirmationModal();
    }

    private bool IsLayoutValidForCount(HotbarLayout layout, int count) {
        if (count == 12)
            return layout == HotbarLayout.Grid12x1 || layout == HotbarLayout.Grid6x2 || layout == HotbarLayout.Grid4x3 || layout == HotbarLayout.Grid3x4 || layout == HotbarLayout.Grid2x6 || layout == HotbarLayout.Grid1x12;
        if (count == 16)
            return layout == HotbarLayout.Grid16x1 || layout == HotbarLayout.Grid8x2 || layout == HotbarLayout.Grid4x4 || layout == HotbarLayout.Grid2x8 || layout == HotbarLayout.Grid1x16;
        if (count == 36)
            return layout == HotbarLayout.Grid18x2 || layout == HotbarLayout.Grid12x3 || layout == HotbarLayout.Grid9x4 || layout == HotbarLayout.Grid6x6 || layout == HotbarLayout.Grid4x9 || layout == HotbarLayout.Grid3x12 || layout == HotbarLayout.Grid2x18;
        return false;
    }

    private void DrawDeleteConfirmationModal() {
        if (this.isDeleteDialogOpen) {
            ImGui.OpenPopup(this.localization.Translate("config_hb_del_title"));
            this.isDeleteDialogOpen = false;
        }

        if (ImGui.BeginPopupModal(this.localization.Translate("config_hb_del_title"), ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings)) {
            ImGui.Text(this.localization.Translate("config_hb_del_desc", this.hotbarToDelete?.Name ?? "Unknown"));
            ImGui.TextColored(new Vector4(0.8f, 0.2f, 0.2f, 1.0f), this.localization.Translate("config_hb_del_warn"));
            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();

            if (ImGui.Button(this.localization.Translate("config_common_yes_delete"), new Vector2(120, 0))) {
                if (this.hotbarToDelete != null) {
                    var context = this.contextService.GetCurrentContext();
                    context.Hotbars.Remove(this.hotbarToDelete);
                    this.resolvedCache.Remove(this.hotbarToDelete.Id);
                    if (this.selectedHotbar == this.hotbarToDelete) this.selectedHotbar = null;

                    this.configService.Save();
                    this.contextService.NotifyHotbarsChanged();
                }
                ImGui.CloseCurrentPopup();
            }
            ImGui.SameLine();
            if (ImGui.Button(this.localization.Translate("config_common_cancel"), new Vector2(120, 0))) ImGui.CloseCurrentPopup();

            ImGui.EndPopup();
        }
    }

    private void DrawMultiSelectCombo(string label, List<string> items, HashSet<string> selectedItems, ref bool changed) {
        var preview = selectedItems.Count == 0
            ? this.localization.Translate("config_common_all")
            : $"{selectedItems.Count} {this.localization.Translate("config_common_selected")}";

        if (ImGui.BeginCombo(label, preview)) {
            bool allSelected = selectedItems.Count == 0;
            if (ImGui.Checkbox(this.localization.Translate("config_common_all"), ref allSelected)) {
                selectedItems.Clear();
                changed = true;
            }

            ImGui.Separator();

            foreach (var item in items) {
                bool isSelected = selectedItems.Contains(item);
                if (ImGui.Checkbox(item, ref isSelected)) {
                    if (isSelected) selectedItems.Add(item);
                    else selectedItems.Remove(item);

                    changed = true;
                }
            }
            ImGui.EndCombo();
        }
    }

    public void Dispose() {
        this.emoteCache.CacheUpdated -= this.OnCacheOrContextInvalidated;
        this.contextService.ContextChanged -= this.OnContextSwitched;
        this.contextService.HotbarsChanged -= this.InvalidateResolvedHotbars;
    }
}