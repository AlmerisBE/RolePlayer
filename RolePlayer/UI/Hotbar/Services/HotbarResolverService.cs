namespace RolePlayer.UI.Hotbar.Services;

using RolePlayer.Core.Configuration.Contracts;
using RolePlayer.Core.Configuration.Models;
using RolePlayer.Core.Emotes.Models;
using RolePlayer.Core.Macros.Contracts;
using RolePlayer.Core.MetaData.Contracts;
using RolePlayer.UI.Hotbar.Contracts;
using RolePlayer.UI.Hotbar.Models;
using System;
using System.Collections.Generic;
using System.Linq;

public class HotbarResolverService : IHotbarResolverService {
    private IGroupManagementService groupManagementService;
    private ITagManagementService tagManagementService;
    private IMacroManagementService macroManagementService;
    private IContextManagementService contextManagementService;

    public HotbarResolverService(
        IGroupManagementService groupManagementService,
        ITagManagementService tagManagementService,
        IMacroManagementService macroManagementService,
        IContextManagementService contextManagementService) {

        this.groupManagementService = groupManagementService;
        this.tagManagementService = tagManagementService;
        this.macroManagementService = macroManagementService;
        this.contextManagementService = contextManagementService;
    }

    public List<ResolvedHotbarItem> ResolveItemsForHotbar(HotbarConfig config, IEnumerable<EnrichedEmote> allCachedEmotes) {
        var results = new List<ResolvedHotbarItem>();
        var allMacros = this.macroManagementService.GetMacros();

        if (config.PopulationMode == HotbarPopulationMode.Manual) {
            var manualEmotes = new HashSet<uint>(config.ManualEmoteIds);
            foreach (var e in allCachedEmotes) {
                if (!e.IsUnlocked || e.IconId == 0 || !manualEmotes.Contains(e.Id)) continue;
                results.Add(new ResolvedHotbarItem {
                    EmoteId = e.Id,
                    Name = e.Name,
                    IconId = e.IconId,
                    HasVariations = e.HasVariations,
                    IsModded = e.IsModded,
                    ModName = e.ModName,
                    CommandText = e.LocalizedCommand
                });
            }

            var manualMacros = new HashSet<Guid>(config.ManualMacroIds);
            foreach (var m in allMacros) {
                if (!manualMacros.Contains(m.Id)) continue;
                results.Add(new ResolvedHotbarItem {
                    MacroId = m.Id,
                    MacroReference = m,
                    Name = m.Name,
                    IconId = m.IconId,
                    CommandText = "Macro"
                });
            }

            return this.ApplyCustomOrder(results, config.CustomOrder);
        }

        var query = config.SearchQuery.Trim();
        bool hasSearch = !string.IsNullOrEmpty(query);
        bool hasCatFilter = config.SelectedCategories.Count > 0;
        bool hasGroupFilter = config.SelectedGroups.Count > 0;
        bool hasTagFilter = config.SelectedTags.Count > 0;

        if (config.TargetType == HotbarTargetType.Emotes || config.TargetType == HotbarTargetType.Mixed) {
            foreach (var emote in allCachedEmotes) {
                if (!emote.IsUnlocked || emote.IconId == 0) continue;
                if (config.ShowModdedOnly && !emote.IsModded) continue;

                IEnumerable<string>? emoteTags = null;

                if (hasSearch) {
                    emoteTags = this.tagManagementService.GetTagsForEmote(emote.Id);
                    if (!MatchesEmoteQuery(emote, emoteTags, query)) continue;
                }

                if (hasCatFilter && !config.SelectedCategories.Contains(emote.Category)) continue;

                var customGroup = this.groupManagementService.GetGroupForEmote(emote.Id);
                if (hasGroupFilter && (string.IsNullOrEmpty(customGroup) || !config.SelectedGroups.Contains(customGroup))) continue;

                if (hasTagFilter) {
                    var tags = emoteTags ?? this.tagManagementService.GetTagsForEmote(emote.Id);
                    if (!HasAnySelectedTag(config.SelectedTags, tags)) continue;
                }

                results.Add(new ResolvedHotbarItem {
                    EmoteId = emote.Id,
                    Name = emote.Name,
                    IconId = emote.IconId,
                    HasVariations = emote.HasVariations,
                    IsModded = emote.IsModded,
                    ModName = emote.ModName,
                    CommandText = emote.LocalizedCommand
                });
            }
        }

        if (config.TargetType == HotbarTargetType.Macros || config.TargetType == HotbarTargetType.Mixed) {
            foreach (var macro in allMacros) {
                var tags = this.tagManagementService.GetTagsForMacro(macro.Id);

                if (hasSearch) {
                    bool matchesName = macro.Name.Contains(query, StringComparison.OrdinalIgnoreCase);
                    bool matchesTag = tags.Any(t => t.Contains(query, StringComparison.OrdinalIgnoreCase));
                    if (!matchesName && !matchesTag) continue;
                }

                var customGroup = this.groupManagementService.GetGroupForMacro(macro.Id);
                if (hasGroupFilter && (string.IsNullOrEmpty(customGroup) || !config.SelectedGroups.Contains(customGroup))) continue;

                if (hasTagFilter && !HasAnySelectedTag(config.SelectedTags, tags)) continue;

                results.Add(new ResolvedHotbarItem {
                    MacroId = macro.Id,
                    MacroReference = macro,
                    Name = macro.Name,
                    IconId = macro.IconId,
                    CommandText = "Macro"
                });
            }
        }

        return this.ApplyCustomOrder(results, config.CustomOrder);
    }

    private static bool MatchesEmoteQuery(EnrichedEmote emote, IEnumerable<string> tags, string query) {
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

    private List<ResolvedHotbarItem> ApplyCustomOrder(List<ResolvedHotbarItem> items, List<string> customOrder) {
        if (items.Count == 0 || customOrder == null || customOrder.Count == 0) return items;

        var orderMap = new Dictionary<string, int>(customOrder.Count, StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < customOrder.Count; i++) orderMap[customOrder[i]] = i;

        return items.OrderBy(item => {
            string idKey = item.EmoteId.HasValue
                ? $"E:{item.EmoteId.Value}"
                : $"M:{item.MacroId?.ToString() ?? string.Empty}";

            return orderMap.TryGetValue(idKey, out int index) ? index : int.MaxValue;
        }).ThenBy(item => item.Name).ToList();
    }

    public void UpdateCustomOrder(HotbarConfig config, IReadOnlyList<ResolvedHotbarItem> currentItems, int sourceIndex, int targetIndex) {
        if (sourceIndex == targetIndex) return;
        if (sourceIndex < 0 || targetIndex < 0 || sourceIndex >= currentItems.Count || targetIndex >= currentItems.Count) return;

        config.CustomOrder = currentItems.Select(item => item.EmoteId.HasValue
            ? $"E:{item.EmoteId.Value}"
            : $"M:{item.MacroId?.ToString() ?? string.Empty}").ToList();

        var itemToMove = config.CustomOrder[sourceIndex];
        config.CustomOrder.RemoveAt(sourceIndex);
        config.CustomOrder.Insert(targetIndex, itemToMove);
    }
}