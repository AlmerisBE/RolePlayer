namespace RolePlayer.UI.EmoteBrowser.Presenters;

using RolePlayer.Core.Configuration.Contracts;
using RolePlayer.Core.Configuration.Models;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.Core.Emotes.Models;
using RolePlayer.Core.MetaData.Contracts;
using RolePlayer.UI.EmoteBrowser.Contracts;
using RolePlayer.UI.Localization.Contracts;
using System;
using System.Collections.Generic;
using System.Linq;

public class EmoteBrowserPresenter : IEmoteBrowserPresenter {
    private IEmoteCache emoteCache;
    private IContextManagementService contextService;
    private IGroupManagementService groupManagementService;
    private ITagManagementService tagManagementService;
    private ILocalizationService localization;
    private IEmoteSelectionState selectionState;

    private List<string> availableCategories = new();
    private Dictionary<string, IReadOnlyList<EnrichedEmote>> groupedEmotes = new();
    private List<KeyValuePair<string, IReadOnlyList<EnrichedEmote>>> orderedGroups = new();

    private string searchQuery = string.Empty;
    private int sortColumn = -1;
    private bool sortDescending = false;

    public bool IsLoading => !this.emoteCache.IsReady;
    public IReadOnlyList<string> AvailableCategories => this.availableCategories;
    public IReadOnlyDictionary<string, IReadOnlyList<EnrichedEmote>> GroupedEmotes => this.groupedEmotes;
    public IReadOnlyList<KeyValuePair<string, IReadOnlyList<EnrichedEmote>>> OrderedGroups => this.orderedGroups;

    public string SearchQuery {
        get => this.searchQuery;
        set {
            if (this.searchQuery == value) return;
            this.searchQuery = value;
            this.ApplyFilters();
        }
    }

    public EmoteBrowserPresenter(
        IEmoteCache emoteCache,
        IContextManagementService contextService,
        IGroupManagementService groupManagementService,
        ITagManagementService tagManagementService,
        ILocalizationService localization,
        IEmoteSelectionState selectionState) {

        this.emoteCache = emoteCache;
        this.contextService = contextService;
        this.groupManagementService = groupManagementService;
        this.tagManagementService = tagManagementService;
        this.localization = localization;
        this.selectionState = selectionState;
    }

    public void Initialize() {
        this.emoteCache.CacheUpdated += this.Refresh;
        this.contextService.ContextChanged += this.ApplyFilters;
        this.Refresh();
    }

    public void Refresh() {
        if (!this.emoteCache.IsReady) return;

        var emotes = this.emoteCache.GetCachedEmotes();
        var uniqueCategories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var emote in emotes)
            if (!string.IsNullOrEmpty(emote.Category)) uniqueCategories.Add(emote.Category);

        if (this.selectionState.SelectedEmote != null) {
            uint selectedId = this.selectionState.SelectedEmote.Id;
            this.selectionState.SelectedEmote = emotes.FirstOrDefault(e => e.Id == selectedId);
        }

        this.availableCategories = uniqueCategories.OrderBy(c => c, StringComparer.OrdinalIgnoreCase).ToList();
        this.ApplyFilters();
    }

    public void ApplyFilters() {
        var emotes = this.emoteCache.GetCachedEmotes();
        var newGroupedEmotes = new Dictionary<string, List<EnrichedEmote>>(StringComparer.OrdinalIgnoreCase);
        var context = this.contextService.GetCurrentContext();

        var query = this.searchQuery.Trim();
        bool hasSearch = !string.IsNullOrEmpty(query);
        bool hasCatFilter = context.SelectedCategories.Count > 0;
        bool hasGroupFilter = context.SelectedGroups.Count > 0;
        bool hasTagFilter = context.SelectedTags.Count > 0;

        foreach (var emote in emotes) {
            if (context.ShowModdedOnly && !emote.IsModded) continue;

            if (context.UnlockFilter == UnlockFilterMode.Unlocked && !emote.IsUnlocked) continue;
            if (context.UnlockFilter == UnlockFilterMode.Locked && emote.IsUnlocked) continue;

            IEnumerable<string>? cachedTags = null;

            if (hasSearch) {
                cachedTags = this.tagManagementService.GetTagsForEmote(emote.Id);
                if (!MatchesSearchQuery(emote, cachedTags, query)) continue;
            }

            if (hasCatFilter && !context.SelectedCategories.Contains(emote.Category)) continue;

            var customGroup = this.groupManagementService.GetGroupForEmote(emote.Id);
            if (hasGroupFilter && (string.IsNullOrEmpty(customGroup) || !context.SelectedGroups.Contains(customGroup))) continue;

            if (hasTagFilter) {
                var tags = cachedTags ?? this.tagManagementService.GetTagsForEmote(emote.Id);
                if (!HasAnySelectedTag(context.SelectedTags, tags)) continue;
            }

            string groupKey = this.localization.Translate("browser_all");

            if (context.CurrentGrouping == GroupingMode.NativeCategory)
                groupKey = string.IsNullOrEmpty(emote.Category) ? this.localization.Translate("browser_uncategorized") : emote.Category;
            else if (context.CurrentGrouping == GroupingMode.CustomGroup)
                groupKey = string.IsNullOrEmpty(customGroup) ? this.localization.Translate("browser_ungrouped") : customGroup;

            if (!newGroupedEmotes.TryGetValue(groupKey, out var groupList)) {
                groupList = new List<EnrichedEmote>();
                newGroupedEmotes[groupKey] = groupList;
            }

            groupList.Add(emote);
        }

        var finalizedDictionary = new Dictionary<string, IReadOnlyList<EnrichedEmote>>(newGroupedEmotes.Count, StringComparer.OrdinalIgnoreCase);
        var sortedGroups = new List<KeyValuePair<string, IReadOnlyList<EnrichedEmote>>>(newGroupedEmotes.Count);

        foreach (var key in newGroupedEmotes.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase)) {
            IEnumerable<EnrichedEmote> list = newGroupedEmotes[key];

            if (this.sortColumn == 1)
                list = this.sortDescending ? list.OrderByDescending(e => e.Name) : list.OrderBy(e => e.Name);
            else if (this.sortColumn == 2)
                list = this.sortDescending ? list.OrderByDescending(e => e.LocalizedCommand) : list.OrderBy(e => e.LocalizedCommand);

            var materialized = list as IReadOnlyList<EnrichedEmote> ?? list.ToList();
            finalizedDictionary[key] = materialized;
            sortedGroups.Add(new KeyValuePair<string, IReadOnlyList<EnrichedEmote>>(key, materialized));
        }

        this.groupedEmotes = finalizedDictionary;
        this.orderedGroups = sortedGroups;
    }

    public void SetSort(int columnIndex, bool descending) {
        if (this.sortColumn == columnIndex && this.sortDescending == descending) return;

        this.sortColumn = columnIndex;
        this.sortDescending = descending;
        this.ApplyFilters();
    }

    private static bool MatchesSearchQuery(EnrichedEmote emote, IEnumerable<string> tags, string query) {
        if (emote.Name.Contains(query, StringComparison.OrdinalIgnoreCase)) return true;
        if (emote.LocalizedCommand.Contains(query, StringComparison.OrdinalIgnoreCase)) return true;
        if (!string.IsNullOrEmpty(emote.EnglishCommand) && emote.EnglishCommand.Contains(query, StringComparison.OrdinalIgnoreCase)) return true;
        if (!string.IsNullOrEmpty(emote.ModName) && emote.ModName.Contains(query, StringComparison.OrdinalIgnoreCase)) return true;

        foreach (var tag in tags)
            if (tag.Contains(query, StringComparison.OrdinalIgnoreCase)) return true;

        return false;
    }

    private static bool HasAnySelectedTag(HashSet<string> selectedTags, IEnumerable<string> itemTags) {
        foreach (var tag in itemTags)
            if (selectedTags.Any(s => s.Equals(tag, StringComparison.OrdinalIgnoreCase))) return true;

        return false;
    }

    public void Dispose() {
        this.emoteCache.CacheUpdated -= this.Refresh;
        this.contextService.ContextChanged -= this.ApplyFilters;
    }
}