namespace RolePlayer.Core.MetaData.Services;

using RolePlayer.Core.Configuration.Contracts;
using RolePlayer.Core.MetaData.Contracts;
using RolePlayer.Core.MetaData.Models;
using System;
using System.Collections.Generic;
using System.Linq;

public class GroupManagementService : IGroupManagementService {
    private IContextManagementService contextService;
    private IConfigurationService configService;

    public GroupManagementService(IContextManagementService contextService, IConfigurationService configService) {
        this.contextService = contextService;
        this.configService = configService;
    }

    public IEnumerable<EmoteGroup> GetGroups() {
        return this.contextService.GetCurrentContext().EmoteGroups;
    }

    public void CreateGroup(EmoteGroup group) {
        if (group == null || string.IsNullOrWhiteSpace(group.Name)) return;

        group.Name = group.Name.Trim();
        var context = this.contextService.GetCurrentContext();
        if (context.EmoteGroups.Any(g => g.Name.Equals(group.Name, StringComparison.OrdinalIgnoreCase))) return;

        context.EmoteGroups.Add(group);
        this.configService.Save();
    }

    public void UpdateGroup(string oldName, string newName, string description) {
        if (string.IsNullOrWhiteSpace(oldName) || string.IsNullOrWhiteSpace(newName)) return;

        string trimmedNewName = newName.Trim();
        var context = this.contextService.GetCurrentContext();
        var group = context.EmoteGroups.FirstOrDefault(g => g.Name.Equals(oldName, StringComparison.OrdinalIgnoreCase));
        if (group == null) return;

        bool isSameName = oldName.Equals(trimmedNewName, StringComparison.OrdinalIgnoreCase);
        if (!isSameName && context.EmoteGroups.Any(g => g.Name.Equals(trimmedNewName, StringComparison.OrdinalIgnoreCase))) return;

        string previousName = group.Name;
        group.Name = trimmedNewName;
        group.Description = description;

        bool hotbarsAffected = false;

        if (previousName != trimmedNewName) {
            var emoteKeys = context.EmoteToGroupMap
                .Where(kvp => kvp.Value.Equals(previousName, StringComparison.OrdinalIgnoreCase))
                .Select(kvp => kvp.Key)
                .ToList();
            foreach (var key in emoteKeys) context.EmoteToGroupMap[key] = trimmedNewName;

            var macroKeys = context.MacroToGroupMap
                .Where(kvp => kvp.Value.Equals(previousName, StringComparison.OrdinalIgnoreCase))
                .Select(kvp => kvp.Key)
                .ToList();
            foreach (var key in macroKeys) context.MacroToGroupMap[key] = trimmedNewName;

            if (RemoveCaseInsensitive(context.SelectedGroups, previousName)) context.SelectedGroups.Add(trimmedNewName);

            foreach (var hotbar in context.Hotbars) {
                if (RemoveCaseInsensitive(hotbar.SelectedGroups, previousName)) {
                    hotbar.SelectedGroups.Add(trimmedNewName);
                    hotbarsAffected = true;
                }
            }
        }

        this.configService.Save();
        if (hotbarsAffected) this.contextService.NotifyHotbarsChanged();
    }

    public void DeleteGroup(string groupName) {
        if (string.IsNullOrWhiteSpace(groupName)) return;

        var context = this.contextService.GetCurrentContext();
        if (context.EmoteGroups.RemoveAll(g => g.Name.Equals(groupName, StringComparison.OrdinalIgnoreCase)) == 0) return;

        var emoteKeys = context.EmoteToGroupMap
            .Where(kvp => kvp.Value.Equals(groupName, StringComparison.OrdinalIgnoreCase))
            .Select(kvp => kvp.Key)
            .ToList();
        foreach (var key in emoteKeys) context.EmoteToGroupMap.Remove(key);

        var macroKeys = context.MacroToGroupMap
            .Where(kvp => kvp.Value.Equals(groupName, StringComparison.OrdinalIgnoreCase))
            .Select(kvp => kvp.Key)
            .ToList();
        foreach (var key in macroKeys) context.MacroToGroupMap.Remove(key);

        RemoveCaseInsensitive(context.SelectedGroups, groupName);

        bool hotbarsAffected = false;
        foreach (var hotbar in context.Hotbars)
            hotbarsAffected |= RemoveCaseInsensitive(hotbar.SelectedGroups, groupName);

        this.configService.Save();
        if (hotbarsAffected) this.contextService.NotifyHotbarsChanged();
    }

    public string? GetGroupForEmote(uint emoteId) {
        var context = this.contextService.GetCurrentContext();
        return context.EmoteToGroupMap.TryGetValue(emoteId, out var group) ? group : null;
    }

    public void AssignEmoteToGroup(uint emoteId, string groupName) {
        var context = this.contextService.GetCurrentContext();
        context.EmoteToGroupMap[emoteId] = groupName;
        this.configService.Save();
    }

    public void RemoveEmoteFromGroup(uint emoteId) {
        var context = this.contextService.GetCurrentContext();
        if (context.EmoteToGroupMap.Remove(emoteId)) this.configService.Save();
    }

    public string? GetGroupForMacro(Guid macroId) {
        var context = this.contextService.GetCurrentContext();
        return context.MacroToGroupMap.TryGetValue(macroId, out var group) ? group : null;
    }

    public void AssignMacroToGroup(Guid macroId, string groupName) {
        var context = this.contextService.GetCurrentContext();
        context.MacroToGroupMap[macroId] = groupName;
        this.configService.Save();
    }

    public void RemoveMacroFromGroup(Guid macroId) {
        var context = this.contextService.GetCurrentContext();
        if (context.MacroToGroupMap.Remove(macroId)) this.configService.Save();
    }

    public int GetGroupEmoteCount(string groupName) {
        return this.contextService.GetCurrentContext().EmoteToGroupMap.Values.Count(g => g.Equals(groupName, StringComparison.OrdinalIgnoreCase));
    }

    private static bool RemoveCaseInsensitive(HashSet<string> set, string target) {
        return set.RemoveWhere(s => s.Equals(target, StringComparison.OrdinalIgnoreCase)) > 0;
    }
}