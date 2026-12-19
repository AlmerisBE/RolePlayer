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
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;

public class StatisticsTab : IEmoteBrowserTab, IDisposable {
    private sealed class EmoteRowDisplayCache {
        public string Name = string.Empty;
        public bool IsModded;
        public int PlayCount = -1;
        public int ShareTenths = -1;
        public long TotalSeconds = -1;
        public string ModdedDisplayName = string.Empty;
        public string ProgressText = string.Empty;
        public string DurationText = string.Empty;
    }

    private sealed class ModRowDisplayCache {
        public int PlayCount = -1;
        public int ShareTenths = -1;
        public int DistinctCount = -1;
        public long TotalSeconds = -1;
        public string ProgressText = string.Empty;
        public string DistinctCountText = string.Empty;
        public string DurationText = string.Empty;
    }

    private static readonly StatisticsSortMode[] SortModes = Enum.GetValues<StatisticsSortMode>();
    private static readonly string ResetIcon = FontAwesomeIcon.Trash.ToIconString();
    private static readonly string ResetButtonLabel = $"{ResetIcon}##ResetStatsBtn";
    private static readonly string PlayIcon = FontAwesomeIcon.Play.ToIconString();
    private static readonly string[] RankLabels = BuildRankLabels(512);

    private IStatisticsPresenter presenter;
    private IEmoteExecutionService executionService;
    private ITextureProvider textureProvider;
    private ILocalizationService localization;

    private readonly Dictionary<uint, EmoteRowDisplayCache> emoteRowCaches = new();
    private readonly Dictionary<string, ModRowDisplayCache> modRowCaches = new(StringComparer.OrdinalIgnoreCase);

    private bool openResetConfirmation = false;

    private int cachedTotalExecs = -1;
    private int cachedModdedExecs = -1;
    private int cachedSessionExecs = -1;
    private int cachedDistinctEmotes = -1;
    private int cachedDistinctMods = -1;
    private string cachedTotalPlaysText = "0";
    private string cachedModdedPlaysText = "0 (0%)";
    private string cachedSessionPlaysText = "0";
    private string cachedUniqueCountsText = "0 / 0";

    private int cachedEmotesTabCount = -1;
    private string? cachedEmotesTabTitle;
    private string cachedEmotesSubTabLabel = string.Empty;

    private int cachedModsTabCount = -1;
    private string? cachedModsTabTitle;
    private string cachedModsSubTabLabel = string.Empty;

    private string? cachedResetModalRawTitle;
    private string cachedResetPopupTitle = string.Empty;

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

        if (this.presenter.TotalEmoteExecutions == 0 && (this.emoteRowCaches.Count > 0 || this.modRowCaches.Count > 0)) {
            this.emoteRowCaches.Clear();
            this.modRowCaches.Clear();
        }

        this.DrawSummaryMetrics();

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        this.DrawToolbar();

        ImGui.Spacing();

        if (ImGui.BeginTabBar("StatisticsViewTabs")) {
            if (ImGui.BeginTabItem(this.GetEmotesSubTabLabel())) {
                this.DrawTopEmotesTable();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem(this.GetModsSubTabLabel())) {
                this.DrawTopModsTable();
                ImGui.EndTabItem();
            }

            ImGui.EndTabBar();
        }

        this.DrawResetConfirmationModal();
    }

    private void DrawSummaryMetrics() {
        if (!ImGui.BeginTable("StatsKpiTable", 4, ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.SizingStretchSame)) return;

        this.EnsureKpiStringsCached();

        ImGui.TableNextRow();

        ImGui.TableNextColumn();
        ImGui.TextDisabled(this.localization.Translate("stats_kpi_total_plays"));
        ImGui.TextUnformatted(this.cachedTotalPlaysText);

        ImGui.TableNextColumn();
        ImGui.TextDisabled(this.localization.Translate("stats_kpi_modded_plays"));
        ImGui.TextColored(new Vector4(0.30f, 0.88f, 0.42f, 1.0f), this.cachedModdedPlaysText);

        ImGui.TableNextColumn();
        ImGui.TextDisabled(this.localization.Translate("stats_kpi_session_plays"));
        ImGui.TextUnformatted(this.cachedSessionPlaysText);

        ImGui.TableNextColumn();
        ImGui.TextDisabled(this.localization.Translate("stats_kpi_unique"));
        ImGui.TextUnformatted(this.cachedUniqueCountsText);

        ImGui.EndTable();
    }

    private void EnsureKpiStringsCached() {
        int total = this.presenter.TotalEmoteExecutions;
        int modded = this.presenter.TotalModdedExecutions;
        int session = this.presenter.SessionEmoteExecutions;
        int distinctEmotes = this.presenter.DistinctEmotesUsedCount;
        int distinctMods = this.presenter.DistinctModsUsedCount;

        bool isValid = this.cachedTotalExecs == total &&
                       this.cachedModdedExecs == modded &&
                       this.cachedSessionExecs == session &&
                       this.cachedDistinctEmotes == distinctEmotes &&
                       this.cachedDistinctMods == distinctMods;

        if (isValid) return;

        this.cachedTotalExecs = total;
        this.cachedModdedExecs = modded;
        this.cachedSessionExecs = session;
        this.cachedDistinctEmotes = distinctEmotes;
        this.cachedDistinctMods = distinctMods;

        float moddedPct = total > 0 ? (modded * 100f) / total : 0f;
        this.cachedTotalPlaysText = total.ToString(CultureInfo.InvariantCulture);
        this.cachedModdedPlaysText = $"{modded} ({moddedPct:0.#}%)";
        this.cachedSessionPlaysText = session.ToString(CultureInfo.InvariantCulture);
        this.cachedUniqueCountsText = $"{distinctEmotes} / {distinctMods}";
    }

    private string GetEmotesSubTabLabel() {
        int count = this.presenter.FilteredEmotes.Count;
        string title = this.localization.Translate("stats_subtab_emotes");
        if (this.cachedEmotesTabCount != count || !string.Equals(this.cachedEmotesTabTitle, title, StringComparison.Ordinal)) {
            this.cachedEmotesTabCount = count;
            this.cachedEmotesTabTitle = title;
            this.cachedEmotesSubTabLabel = $"{title} ({count})###StatsEmotesSubTab";
        }
        return this.cachedEmotesSubTabLabel;
    }

    private string GetModsSubTabLabel() {
        int count = this.presenter.FilteredMods.Count;
        string title = this.localization.Translate("stats_subtab_mods");
        if (this.cachedModsTabCount != count || !string.Equals(this.cachedModsTabTitle, title, StringComparison.Ordinal)) {
            this.cachedModsTabCount = count;
            this.cachedModsTabTitle = title;
            this.cachedModsSubTabLabel = $"{title} ({count})###StatsModsSubTab";
        }
        return this.cachedModsSubTabLabel;
    }

    private void DrawToolbar() {
        ImGui.PushFont(UiBuilder.IconFont);
        float resetBtnWidth = ImGui.CalcTextSize(ResetIcon).X + ImGui.GetStyle().FramePadding.X * 2f;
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
            for (int i = 0; i < SortModes.Length; i++) {
                StatisticsSortMode mode = SortModes[i];
                if (ImGui.Selectable(this.GetSortModeLabel(mode), this.presenter.SortMode == mode))
                    this.presenter.SortMode = mode;
            }
            ImGui.EndCombo();
        }

        ImGui.SameLine();

        ImGui.BeginDisabled(this.presenter.TotalEmoteExecutions == 0);
        ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.75f, 0.20f, 0.20f, 1.0f));
        ImGui.PushFont(UiBuilder.IconFont);
        if (ImGui.Button(ResetButtonLabel)) this.openResetConfirmation = true;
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
        var rowCache = this.GetOrUpdateEmoteRowCache(item);

        ImGui.TableNextRow(ImGuiTableRowFlags.None, 26f);

        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        ImGui.TextDisabled(GetRankLabel(rank));

        ImGui.TableNextColumn();
        this.DrawIcon(item.IconId, 22f);

        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        if (item.IsModded) {
            ImGui.TextColored(new Vector4(0.25f, 0.85f, 0.35f, 1.0f), rowCache.ModdedDisplayName);
            if (ImGui.IsItemHovered() && !string.IsNullOrEmpty(item.ActiveModName))
                ImGui.SetTooltip($"{item.Command}\n{this.localization.Translate("browser_details_modified_by", item.ActiveModName)}");
        }
        else {
            ImGui.TextUnformatted(item.Name);
            if (ImGui.IsItemHovered() && !string.IsNullOrEmpty(item.Command))
                ImGui.SetTooltip(item.Command);
        }

        ImGui.TableNextColumn();
        ImGui.ProgressBar(item.UsageShare, new Vector2(-1f, ImGui.GetFrameHeight()), rowCache.ProgressText);

        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        ImGui.TextDisabled(rowCache.DurationText);

        ImGui.TableNextColumn();
        if (item.IsUnlocked && !string.IsNullOrWhiteSpace(item.Command)) {
            ImGui.PushID((int)item.EmoteId);
            ImGui.PushFont(UiBuilder.IconFont);
            if (ImGui.Button(PlayIcon, new Vector2(-1f, 0f))) this.executionService.ExecuteEmote(item.EmoteId);
            ImGui.PopFont();
            ImGui.PopID();

            if (ImGui.IsItemHovered()) ImGui.SetTooltip(this.localization.Translate("browser_ctx_execute"));
        }
    }

    private EmoteRowDisplayCache GetOrUpdateEmoteRowCache(EmoteUsageSummary item) {
        if (!this.emoteRowCaches.TryGetValue(item.EmoteId, out var entry)) {
            entry = new EmoteRowDisplayCache();
            this.emoteRowCaches[item.EmoteId] = entry;
        }

        if (entry.IsModded != item.IsModded || !string.Equals(entry.Name, item.Name, StringComparison.Ordinal)) {
            entry.Name = item.Name;
            entry.IsModded = item.IsModded;
            entry.ModdedDisplayName = item.IsModded ? $"★ {item.Name}" : item.Name;
        }

        int shareTenths = (int)MathF.Round(item.UsageShare * 1000f);
        if (entry.PlayCount != item.PlayCount || entry.ShareTenths != shareTenths) {
            entry.PlayCount = item.PlayCount;
            entry.ShareTenths = shareTenths;
            entry.ProgressText = $"{item.PlayCount} ({item.UsageShare * 100f:0.#}%)";
        }

        long totalSeconds = (long)item.TotalDuration.TotalSeconds;
        if (entry.TotalSeconds != totalSeconds) {
            entry.TotalSeconds = totalSeconds;
            entry.DurationText = FormatDuration(item.TotalDuration);
        }

        return entry;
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

    private void DrawModStatRow(int rank, ModUsageSummary item) {
        var rowCache = this.GetOrUpdateModRowCache(item);

        ImGui.TableNextRow(ImGuiTableRowFlags.None, 26f);

        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        ImGui.TextDisabled(GetRankLabel(rank));

        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(new Vector4(0.30f, 0.88f, 0.42f, 1.0f), item.ModName);

        ImGui.TableNextColumn();
        ImGui.ProgressBar(item.UsageShare, new Vector2(-1f, ImGui.GetFrameHeight()), rowCache.ProgressText);

        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(rowCache.DistinctCountText);

        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        ImGui.TextDisabled(rowCache.DurationText);
    }

    private ModRowDisplayCache GetOrUpdateModRowCache(ModUsageSummary item) {
        if (!this.modRowCaches.TryGetValue(item.ModName, out var entry)) {
            entry = new ModRowDisplayCache();
            this.modRowCaches[item.ModName] = entry;
        }

        int shareTenths = (int)MathF.Round(item.UsageShare * 1000f);
        if (entry.PlayCount != item.PlayCount || entry.ShareTenths != shareTenths) {
            entry.PlayCount = item.PlayCount;
            entry.ShareTenths = shareTenths;
            entry.ProgressText = $"{item.PlayCount} ({item.UsageShare * 100f:0.#}%)";
        }

        if (entry.DistinctCount != item.DistinctEmotesCount) {
            entry.DistinctCount = item.DistinctEmotesCount;
            entry.DistinctCountText = item.DistinctEmotesCount.ToString(CultureInfo.InvariantCulture);
        }

        long totalSeconds = (long)item.TotalDuration.TotalSeconds;
        if (entry.TotalSeconds != totalSeconds) {
            entry.TotalSeconds = totalSeconds;
            entry.DurationText = FormatDuration(item.TotalDuration);
        }

        return entry;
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
        string rawTitle = this.localization.Translate("stats_reset_modal_title");
        if (!string.Equals(this.cachedResetModalRawTitle, rawTitle, StringComparison.Ordinal)) {
            this.cachedResetModalRawTitle = rawTitle;
            this.cachedResetPopupTitle = $"{rawTitle}###StatsResetModal";
        }

        if (this.openResetConfirmation) {
            ImGui.OpenPopup(this.cachedResetPopupTitle);
            this.openResetConfirmation = false;
        }

        if (ImGui.BeginPopupModal(this.cachedResetPopupTitle, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoSavedSettings)) {
            ImGui.TextUnformatted(this.localization.Translate("stats_reset_modal_desc"));
            ImGui.TextColored(new Vector4(0.85f, 0.25f, 0.25f, 1.0f), this.localization.Translate("config_hb_del_warn"));

            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();

            if (ImGui.Button(this.localization.Translate("config_common_yes_delete"), new Vector2(130f, 0f))) {
                this.presenter.ResetAllStatistics();
                this.emoteRowCaches.Clear();
                this.modRowCaches.Clear();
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

    public static string FormatDuration(TimeSpan duration) {
        if (duration.TotalHours >= 1.0) return $"{(int)duration.TotalHours}h {duration.Minutes:00}m";
        return $"{duration.Minutes:00}:{duration.Seconds:00}";
    }

    private static string GetRankLabel(int oneBasedRank) {
        if (oneBasedRank >= 1 && oneBasedRank <= RankLabels.Length) return RankLabels[oneBasedRank - 1];
        return oneBasedRank.ToString(CultureInfo.InvariantCulture);
    }

    private static string[] BuildRankLabels(int count) {
        var labels = new string[count];
        for (int i = 0; i < count; i++) labels[i] = (i + 1).ToString(CultureInfo.InvariantCulture);
        return labels;
    }

    public void DrawSidePanel() { }

    public void Dispose() => this.presenter.Dispose();
}