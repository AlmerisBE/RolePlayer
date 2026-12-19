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

public class EmoteBrowserPresenter : IEmoteBrowserPresenter {
    private static readonly Comparison<EnrichedEmote> CompareByNameAsc =
        (a, b) => Comparer<string>.Default.Compare(a.Name, b.Name);

    private static readonly Comparison<EnrichedEmote> CompareByNameDesc =
        (a, b) => Comparer<string>.Default.Compare(b.Name, a.Name);

    private static readonly Comparison<EnrichedEmote> CompareByCommandAsc =
        (a, b) => Comparer<string>.Default.Compare(a.LocalizedCommand, b.LocalizedCommand);

    private static readonly Comparison<EnrichedEmote> CompareByCommandDesc =
        (a, b) => Comparer<string>.Default.Compare(b.LocalizedCommand, a.LocalizedCommand);

    private IEmoteCache emoteCache;
    private IContextManagementService contextService;
    private IGroupManagementService groupManagementService;
    private ITagManagementService tagManagementService;
    private ILocalizationService localization;
    private IEmoteSelectionState selectionState;

    private List<string> availableCategories = new();
    private Dictionary<string, IReadOnlyList<EnrichedEmote>> groupedEmotes = new();
    private List<KeyValuePair<string, IReadOnlyList<EnrichedEmote>>> orderedGroups = new();
    private readonly HashSet<string> selectedTagsLookup = new(StringComparer.OrdinalIgnoreCase);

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

        for (int i = 0; i < emotes.Count; i++) {
            var category = emotes[i].Category;
            if (!string.IsNullOrEmpty(category)) uniqueCategories.Add(category);
        }

        if (this.selectionState.SelectedEmote != null) {
            uint selectedId = this.selectionState.SelectedEmote.Id;
            EnrichedEmote? rebound = null;
            for (int i = 0; i < emotes.Count; i++) {
                if (emotes[i].Id == selectedId) {
                    rebound = emotes[i];
                    break;
                }
            }
            this.selectionState.SelectedEmote = rebound;
        }

        var sortedCategories = new List<string>(uniqueCategories);
        sortedCategories.Sort(StringComparer.OrdinalIgnoreCase);
        this.availableCategories = sortedCategories;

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
        bool needsCustomGroup = hasGroupFilter || context.CurrentGrouping == GroupingMode.CustomGroup;

        this.selectedTagsLookup.Clear();
        if (hasTagFilter) {
            foreach (var selectedTag in context.SelectedTags) this.selectedTagsLookup.Add(selectedTag);
        }

        string allGroupLabel = context.CurrentGrouping == GroupingMode.None
            ? (this.localization.Translate("browser_all") ?? string.Empty)
            : string.Empty;
        string uncategorizedLabel = context.CurrentGrouping == GroupingMode.NativeCategory
            ? (this.localization.Translate("browser_uncategorized") ?? string.Empty)
            : string.Empty;
        string ungroupedLabel = context.CurrentGrouping == GroupingMode.CustomGroup
            ? (this.localization.Translate("browser_ungrouped") ?? string.Empty)
            : string.Empty;

        for (int i = 0; i < emotes.Count; i++) {
            var emote = emotes[i];

            if (context.ShowModdedOnly && !emote.IsModded) continue;

            if (context.UnlockFilter == UnlockFilterMode.Unlocked && !emote.IsUnlocked) continue;
            if (context.UnlockFilter == UnlockFilterMode.Locked && emote.IsUnlocked) continue;

            if (hasCatFilter && !context.SelectedCategories.Contains(emote.Category)) continue;

            string? customGroup = needsCustomGroup ? this.groupManagementService.GetGroupForEmote(emote.Id) : null;
            if (hasGroupFilter && (string.IsNullOrEmpty(customGroup) || !context.SelectedGroups.Contains(customGroup))) continue;

            IEnumerable<string>? cachedTags = null;

            if (hasSearch) {
                cachedTags = this.tagManagementService.GetTagsForEmote(emote.Id);
                if (!MatchesSearchQuery(emote, cachedTags, query)) continue;
            }

            if (hasTagFilter) {
                var tags = cachedTags ?? this.tagManagementService.GetTagsForEmote(emote.Id);
                if (!HasAnySelectedTag(this.selectedTagsLookup, tags)) continue;
            }

            string groupKey = context.CurrentGrouping switch {
                GroupingMode.NativeCategory => string.IsNullOrEmpty(emote.Category) ? uncategorizedLabel : emote.Category,
                GroupingMode.CustomGroup => string.IsNullOrEmpty(customGroup) ? ungroupedLabel : customGroup,
                _ => allGroupLabel
            };

            if (!newGroupedEmotes.TryGetValue(groupKey, out var groupList)) {
                groupList = new List<EnrichedEmote>();
                newGroupedEmotes[groupKey] = groupList;
            }

            groupList.Add(emote);
        }

        var sortedKeys = new List<string>(newGroupedEmotes.Keys);
        sortedKeys.Sort(StringComparer.OrdinalIgnoreCase);

        var comparison = this.ResolveSortComparison();
        var finalizedDictionary = new Dictionary<string, IReadOnlyList<EnrichedEmote>>(sortedKeys.Count, StringComparer.OrdinalIgnoreCase);
        var sortedGroups = new List<KeyValuePair<string, IReadOnlyList<EnrichedEmote>>>(sortedKeys.Count);

        for (int i = 0; i < sortedKeys.Count; i++) {
            string key = sortedKeys[i];
            var list = newGroupedEmotes[key];
            if (comparison != null) list.Sort(comparison);

            finalizedDictionary[key] = list;
            sortedGroups.Add(new KeyValuePair<string, IReadOnlyList<EnrichedEmote>>(key, list));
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

    private Comparison<EnrichedEmote>? ResolveSortComparison() {
        if (this.sortColumn == 1) return this.sortDescending ? CompareByNameDesc : CompareByNameAsc;
        if (this.sortColumn == 2) return this.sortDescending ? CompareByCommandDesc : CompareByCommandAsc;
        return null;
    }

    private static bool MatchesSearchQuery(EnrichedEmote emote, IEnumerable<string> tags, string query) {
        if (emote.Name.Contains(query, StringComparison.OrdinalIgnoreCase)) return true;
        if (emote.LocalizedCommand.Contains(query, StringComparison.OrdinalIgnoreCase)) return true;
        if (!string.IsNullOrEmpty(emote.EnglishCommand) && emote.EnglishCommand.Contains(query, StringComparison.OrdinalIgnoreCase)) return true;
        if (!string.IsNullOrEmpty(emote.ModName) && emote.ModName.Contains(query, StringComparison.OrdinalIgnoreCase)) return true;

        foreach (var tag in tags) {
            if (tag.Contains(query, StringComparison.OrdinalIgnoreCase)) return true;
        }

        return false;
    }

    private static bool HasAnySelectedTag(HashSet<string> selectedTagsLookup, IEnumerable<string> itemTags) {
        foreach (var tag in itemTags) {
            if (selectedTagsLookup.Contains(tag)) return true;
        }

        return false;
    }

    public void Dispose() {
        this.emoteCache.CacheUpdated -= this.Refresh;
        this.contextService.ContextChanged -= this.ApplyFilters;
    }
}