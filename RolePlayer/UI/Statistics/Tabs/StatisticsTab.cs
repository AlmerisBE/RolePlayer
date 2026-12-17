namespace RolePlayer.UI.Statistics.Tabs;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Textures;
using Dalamud.Plugin.Services;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.Core.Statistics.Models;
using RolePlayer.UI.EmoteBrowser.Contracts;
using RolePlayer.UI.Localization.Contracts;
using RolePlayer.UI.Statistics.Contracts;
using RolePlayer.UI.Statistics.Models;
using System;
using System.Numerics;

public class StatisticsTab : IEmoteBrowserTab, IDisposable {
    private IStatisticsPresenter presenter;
    private IEmoteExecutionService executionService;
    private ITextureProvider textureProvider;
    private ILocalizationService localization;

    private bool openResetConfirmation = false;

    public string TabName => this.localization.Translate("stats_tab_name");
    public int SortOrder => 40;
    public bool IsSidePanelOpen => false;

    public StatisticsTab(
        IStatisticsPresenter presenter,
        IEmoteExecutionService executionService,
        ITextureProvider textureProvider,
        ILocalizationService localization) {

        this.presenter = presenter;
        this.executionService = executionService;
        this.textureProvider = textureProvider;
        this.localization = localization;
    }

    public void Draw() {
        this.presenter.RefreshLiveDurationsIfActive();

        this.DrawSummaryMetrics();

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        this.DrawToolbar();

        ImGui.Spacing();

        if (ImGui.BeginTabBar("StatisticsViewTabs")) {
            if (ImGui.BeginTabItem($"{this.localization.Translate("stats_subtab_emotes")} ({this.presenter.FilteredEmotes.Count})###StatsEmotesSubTab")) {
                this.DrawTopEmotesTable();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem($"{this.localization.Translate("stats_subtab_mods")} ({this.presenter.FilteredMods.Count})###StatsModsSubTab")) {
                this.DrawTopModsTable();
                ImGui.EndTabItem();
            }

            ImGui.EndTabBar();
        }

        this.DrawResetConfirmationModal();
    }

    private void DrawSummaryMetrics() {
        if (!ImGui.BeginTable("StatsKpiTable", 4, ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.SizingStretchSame)) return;

        ImGui.TableNextRow();

        ImGui.TableNextColumn();
        ImGui.TextDisabled(this.localization.Translate("stats_kpi_total_plays"));
        ImGui.TextUnformatted(this.presenter.TotalEmoteExecutions.ToString());

        ImGui.TableNextColumn();
        ImGui.TextDisabled(this.localization.Translate("stats_kpi_modded_plays"));
        int total = this.presenter.TotalEmoteExecutions;
        int modded = this.presenter.TotalModdedExecutions;
        float moddedPct = total > 0 ? (modded * 100f) / total : 0f;
        ImGui.TextColored(new Vector4(0.30f, 0.88f, 0.42f, 1.0f), $"{modded} ({moddedPct:0.#}%)");

        ImGui.TableNextColumn();
        ImGui.TextDisabled(this.localization.Translate("stats_kpi_session_plays"));
        ImGui.TextUnformatted(this.presenter.SessionEmoteExecutions.ToString());

        ImGui.TableNextColumn();
        ImGui.TextDisabled(this.localization.Translate("stats_kpi_unique"));
        ImGui.Text($"{this.presenter.DistinctEmotesUsedCount} / {this.presenter.DistinctModsUsedCount}");

        ImGui.EndTable();
    }

    private void DrawToolbar() {
        string resetIcon = FontAwesomeIcon.Trash.ToIconString();
        ImGui.PushFont(UiBuilder.IconFont);
        float resetBtnWidth = ImGui.CalcTextSize(resetIcon).X + ImGui.GetStyle().FramePadding.X * 2f;
        ImGui.PopFont();

        float sortComboWidth = 140f;
        float spacing = ImGui.GetStyle().ItemSpacing.X;
        float searchWidth = Math.Max(80f, ImGui.GetContentRegionAvail().X - sortComboWidth - resetBtnWidth - (spacing * 2f));

        string query = this.presenter.SearchQuery;
        ImGui.SetNextItemWidth(searchWidth);
        if (ImGui.InputTextWithHint("##StatsSearch", this.localization.Translate("stats_search_hint"), ref query, 128))
            this.presenter.SearchQuery = query;

        ImGui.SameLine();

        ImGui.SetNextItemWidth(sortComboWidth);
        string currentSortLabel = this.GetSortModeLabel(this.presenter.SortMode);
        if (ImGui.BeginCombo("##StatsSortCombo", currentSortLabel)) {
            foreach (StatisticsSortMode mode in Enum.GetValues(typeof(StatisticsSortMode))) {
                if (ImGui.Selectable(this.GetSortModeLabel(mode), this.presenter.SortMode == mode))
                    this.presenter.SortMode = mode;
            }
            ImGui.EndCombo();
        }

        ImGui.SameLine();

        ImGui.BeginDisabled(this.presenter.TotalEmoteExecutions == 0);
        ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.75f, 0.20f, 0.20f, 1.0f));
        ImGui.PushFont(UiBuilder.IconFont);
        if (ImGui.Button($"{resetIcon}##ResetStatsBtn")) this.openResetConfirmation = true;
        ImGui.PopFont();
        ImGui.PopStyleColor();
        ImGui.EndDisabled();

        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(this.localization.Translate("stats_reset_tooltip"));
    }

    private void DrawTopEmotesTable() {
        var emotes = this.presenter.FilteredEmotes;
        if (emotes.Count == 0) {
            ImGui.Spacing();
            ImGui.TextDisabled(this.localization.Translate("stats_empty_emotes"));
            return;
        }

        if (!ImGui.BeginChild("StatsEmotesScroll", Vector2.Zero, false)) {
            ImGui.EndChild();
            return;
        }

        var flags = ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit;
        if (ImGui.BeginTable("TopEmotesTable", 6, flags)) {
            ImGui.TableSetupColumn("#", ImGuiTableColumnFlags.WidthFixed, 28f);
            ImGui.TableSetupColumn(this.localization.Translate("browser_col_icon"), ImGuiTableColumnFlags.WidthFixed, 28f);
            ImGui.TableSetupColumn(this.localization.Translate("browser_col_name"), ImGuiTableColumnFlags.WidthStretch, 0.45f);
            ImGui.TableSetupColumn(this.localization.Translate("stats_col_plays"), ImGuiTableColumnFlags.WidthStretch, 0.35f);
            ImGui.TableSetupColumn(this.localization.Translate("stats_col_duration"), ImGuiTableColumnFlags.WidthFixed, 68f);
            ImGui.TableSetupColumn(this.localization.Translate("browser_col_action"), ImGuiTableColumnFlags.WidthFixed, 34f);
            ImGui.TableHeadersRow();

            var clipper = new ImGuiListClipper();
            clipper.Begin(emotes.Count);

            while (clipper.Step()) {
                for (int i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
                    this.DrawEmoteStatRow(i + 1, emotes[i]);
            }

            ImGui.EndTable();
        }

        ImGui.EndChild();
    }

    private void DrawEmoteStatRow(int rank, EmoteUsageSummary item) {
        ImGui.TableNextRow(ImGuiTableRowFlags.None, 26f);

        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        ImGui.TextDisabled(rank.ToString());

        ImGui.TableNextColumn();
        this.DrawIcon(item.IconId, 22f);

        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        if (item.IsModded) {
            ImGui.TextColored(new Vector4(0.25f, 0.85f, 0.35f, 1.0f), $"★ {item.Name}");
            if (ImGui.IsItemHovered() && !string.IsNullOrEmpty(item.ActiveModName))
                ImGui.SetTooltip($"{item.Command}\n{this.localization.Translate("browser_details_modified_by", item.ActiveModName)}");
        }
        else {
            ImGui.TextUnformatted(item.Name);
            if (ImGui.IsItemHovered() && !string.IsNullOrEmpty(item.Command))
                ImGui.SetTooltip(item.Command);
        }

        ImGui.TableNextColumn();
        ImGui.ProgressBar(item.UsageShare, new Vector2(-1f, ImGui.GetFrameHeight()), $"{item.PlayCount} ({item.UsageShare * 100f:0.#}%)");

        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        ImGui.TextDisabled(FormatDuration(item.TotalDuration));

        ImGui.TableNextColumn();
        if (item.IsUnlocked && !string.IsNullOrWhiteSpace(item.Command)) {
            ImGui.PushFont(UiBuilder.IconFont);
            if (ImGui.Button($"{FontAwesomeIcon.Play.ToIconString()}##StatPlay_{item.EmoteId}", new Vector2(-1f, 0f)))
                this.executionService.ExecuteEmote(item.EmoteId);
            ImGui.PopFont();

            if (ImGui.IsItemHovered()) ImGui.SetTooltip(this.localization.Translate("browser_ctx_execute"));
        }
    }

    private void DrawTopModsTable() {
        var mods = this.presenter.FilteredMods;
        if (mods.Count == 0) {
            ImGui.Spacing();
            ImGui.TextDisabled(this.localization.Translate("stats_empty_mods"));
            return;
        }

        if (!ImGui.BeginChild("StatsModsScroll", Vector2.Zero, false)) {
            ImGui.EndChild();
            return;
        }

        var flags = ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit;
        if (ImGui.BeginTable("TopModsTable", 5, flags)) {
            ImGui.TableSetupColumn("#", ImGuiTableColumnFlags.WidthFixed, 28f);
            ImGui.TableSetupColumn(this.localization.Translate("stats_col_mod_name"), ImGuiTableColumnFlags.WidthStretch, 0.50f);
            ImGui.TableSetupColumn(this.localization.Translate("stats_col_plays"), ImGuiTableColumnFlags.WidthStretch, 0.35f);
            ImGui.TableSetupColumn(this.localization.Translate("stats_col_emotes_count"), ImGuiTableColumnFlags.WidthFixed, 60f);
            ImGui.TableSetupColumn(this.localization.Translate("stats_col_duration"), ImGuiTableColumnFlags.WidthFixed, 68f);
            ImGui.TableHeadersRow();

            var clipper = new ImGuiListClipper();
            clipper.Begin(mods.Count);

            while (clipper.Step()) {
                for (int i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
                    this.DrawModStatRow(i + 1, mods[i]);
            }

            ImGui.EndTable();
        }

        ImGui.EndChild();
    }

    private static void DrawModStatRow(int rank, ModUsageSummary item) {
        ImGui.TableNextRow(ImGuiTableRowFlags.None, 26f);

        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        ImGui.TextDisabled(rank.ToString());

        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(new Vector4(0.30f, 0.88f, 0.42f, 1.0f), item.ModName);

        ImGui.TableNextColumn();
        ImGui.ProgressBar(item.UsageShare, new Vector2(-1f, ImGui.GetFrameHeight()), $"{item.PlayCount} ({item.UsageShare * 100f:0.#}%)");

        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(item.DistinctEmotesCount.ToString());

        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        ImGui.TextDisabled(FormatDuration(item.TotalDuration));
    }

    private void DrawIcon(uint iconId, float size) {
        if (iconId == 0) {
            ImGui.Dummy(new Vector2(size, size));
            return;
        }

        try {
            var lookup = new GameIconLookup { IconId = iconId, HiRes = false };
            var wrap = this.textureProvider.GetFromGameIcon(lookup).GetWrapOrDefault();
            if (wrap != null) ImGui.Image(wrap.Handle, new Vector2(size, size));
            else ImGui.Dummy(new Vector2(size, size));
        }
        catch {
            ImGui.Dummy(new Vector2(size, size));
        }
    }

    private void DrawResetConfirmationModal() {
        string popupTitle = $"{this.localization.Translate("stats_reset_modal_title")}###StatsResetModal";

        if (this.openResetConfirmation) {
            ImGui.OpenPopup(popupTitle);
            this.openResetConfirmation = false;
        }

        if (ImGui.BeginPopupModal(popupTitle, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings)) {
            ImGui.TextUnformatted(this.localization.Translate("stats_reset_modal_desc"));
            ImGui.TextColored(new Vector4(0.85f, 0.25f, 0.25f, 1.0f), this.localization.Translate("config_hb_del_warn"));

            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();

            if (ImGui.Button(this.localization.Translate("config_common_yes_delete"), new Vector2(130f, 0f))) {
                this.presenter.ResetAllStatistics();
                ImGui.CloseCurrentPopup();
            }

            ImGui.SameLine();

            if (ImGui.Button(this.localization.Translate("config_common_cancel"), new Vector2(130f, 0f)))
                ImGui.CloseCurrentPopup();

            ImGui.EndPopup();
        }
    }

    private string GetSortModeLabel(StatisticsSortMode mode) {
        return mode switch {
            StatisticsSortMode.TotalDuration => this.localization.Translate("stats_sort_duration"),
            StatisticsSortMode.RecentlyUsed => this.localization.Translate("stats_sort_recent"),
            _ => this.localization.Translate("stats_sort_plays")
        };
    }

    private static string FormatDuration(TimeSpan duration) {
        if (duration.TotalHours >= 1.0)
            return $"{(int)duration.TotalHours}h {duration.Minutes:00}m";
        return $"{duration.Minutes:00}:{duration.Seconds:00}";
    }

    public void DrawSidePanel() { }

    public void Dispose() => this.presenter.Dispose();
}