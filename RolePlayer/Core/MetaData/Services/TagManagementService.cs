namespace RolePlayer.Core.MetaData.Services;

using RolePlayer.Core.Configuration.Contracts;
using RolePlayer.Core.MetaData.Contracts;
using System;
using System.Collections.Generic;
using System.Linq;

public class TagManagementService : ITagManagementService {
    private IContextManagementService contextService;
    private IConfigurationService configurationService;

    public TagManagementService(IContextManagementService contextService, IConfigurationService configurationService) {
        this.contextService = contextService;
        this.configurationService = configurationService;
    }

    public IEnumerable<string> GetAvailableTags() {
        var context = this.contextService.GetCurrentContext();
        return context.AvailableTags ?? Enumerable.Empty<string>();
    }

    public void CreateGlobalTag(string tag) {
        if (string.IsNullOrWhiteSpace(tag)) return;

        string trimmed = tag.Trim();
        var context = this.contextService.GetCurrentContext();
        if (context.AvailableTags.Any(t => t.Equals(trimmed, StringComparison.OrdinalIgnoreCase))) return;

        if (context.AvailableTags.Add(trimmed)) this.configurationService.Save();
    }

    public void RenameGlobalTag(string oldTag, string newTag) {
        if (string.IsNullOrWhiteSpace(oldTag) || string.IsNullOrWhiteSpace(newTag)) return;

        string trimmedNew = newTag.Trim();
        if (oldTag.Equals(trimmedNew, StringComparison.Ordinal)) return;

        var context = this.contextService.GetCurrentContext();
        bool isCasingChangeOnly = oldTag.Equals(trimmedNew, StringComparison.OrdinalIgnoreCase);
        if (!isCasingChangeOnly && context.AvailableTags.Any(t => t.Equals(trimmedNew, StringComparison.OrdinalIgnoreCase))) return;

        if (!ReplaceCaseInsensitive(context.AvailableTags, oldTag, trimmedNew)) return;

        foreach (var tags in context.EmoteTags.Values) ReplaceCaseInsensitive(tags, oldTag, trimmedNew);
        foreach (var tags in context.MacroTags.Values) ReplaceCaseInsensitive(tags, oldTag, trimmedNew);
        ReplaceCaseInsensitive(context.SelectedTags, oldTag, trimmedNew);

        bool hotbarsAffected = false;
        foreach (var hotbar in context.Hotbars)
            hotbarsAffected |= ReplaceCaseInsensitive(hotbar.SelectedTags, oldTag, trimmedNew);

        this.configurationService.Save();
        if (hotbarsAffected) this.contextService.NotifyHotbarsChanged();
    }

    public void DeleteGlobalTag(string tag) {
        if (string.IsNullOrWhiteSpace(tag)) return;

        var context = this.contextService.GetCurrentContext();
        bool changed = RemoveCaseInsensitive(context.AvailableTags, tag);

        foreach (var tags in context.EmoteTags.Values) changed |= RemoveCaseInsensitive(tags, tag);
        foreach (var tags in context.MacroTags.Values) changed |= RemoveCaseInsensitive(tags, tag);
        changed |= RemoveCaseInsensitive(context.SelectedTags, tag);

        bool hotbarsAffected = false;
        foreach (var hotbar in context.Hotbars)
            hotbarsAffected |= RemoveCaseInsensitive(hotbar.SelectedTags, tag);

        changed |= hotbarsAffected;

        if (changed) {
            this.configurationService.Save();
            if (hotbarsAffected) this.contextService.NotifyHotbarsChanged();
        }
    }

    public IEnumerable<string> GetTagsForEmote(uint emoteId) {
        var context = this.contextService.GetCurrentContext();
        if (context.EmoteTags.TryGetValue(emoteId, out var tags)) return tags;
        return Enumerable.Empty<string>();
    }

    public void AddTagToEmote(uint emoteId, string tag) {
        if (string.IsNullOrWhiteSpace(tag)) return;

        string trimmed = tag.Trim();
        var context = this.contextService.GetCurrentContext();
        if (!context.EmoteTags.ContainsKey(emoteId)) context.EmoteTags[emoteId] = new HashSet<string>();

        if (context.EmoteTags[emoteId].Any(t => t.Equals(trimmed, StringComparison.OrdinalIgnoreCase))) return;
        if (context.EmoteTags[emoteId].Add(trimmed)) this.configurationService.Save();
    }

    public void RemoveTagFromEmote(uint emoteId, string tag) {
        var context = this.contextService.GetCurrentContext();
        if (context.EmoteTags.TryGetValue(emoteId, out var tags) && RemoveCaseInsensitive(tags, tag))
            this.configurationService.Save();
    }

    public IEnumerable<string> GetTagsForMacro(Guid macroId) {
        var context = this.contextService.GetCurrentContext();
        if (context.MacroTags.TryGetValue(macroId, out var tags)) return tags;
        return Enumerable.Empty<string>();
    }

    public void AddTagToMacro(Guid macroId, string tag) {
        if (string.IsNullOrWhiteSpace(tag)) return;

        string trimmed = tag.Trim();
        var context = this.contextService.GetCurrentContext();
        if (!context.MacroTags.ContainsKey(macroId)) context.MacroTags[macroId] = new HashSet<string>();

        if (context.MacroTags[macroId].Any(t => t.Equals(trimmed, StringComparison.OrdinalIgnoreCase))) return;
        if (context.MacroTags[macroId].Add(trimmed)) this.configurationService.Save();
    }

    public void RemoveTagFromMacro(Guid macroId, string tag) {
        var context = this.contextService.GetCurrentContext();
        if (context.MacroTags.TryGetValue(macroId, out var tags) && RemoveCaseInsensitive(tags, tag))
            this.configurationService.Save();
    }

    public int GetTagEmoteCount(string tag) {
        return this.contextService.GetCurrentContext().EmoteTags.Values.Count(tags => tags.Any(t => t.Equals(tag, StringComparison.OrdinalIgnoreCase)));
    }

    private static bool RemoveCaseInsensitive(HashSet<string> set, string target) {
        return set.RemoveWhere(s => s.Equals(target, StringComparison.OrdinalIgnoreCase)) > 0;
    }

    private static bool ReplaceCaseInsensitive(HashSet<string> set, string oldValue, string newValue) {
        if (!RemoveCaseInsensitive(set, oldValue)) return false;
        set.Add(newValue);
        return true;
    }
}