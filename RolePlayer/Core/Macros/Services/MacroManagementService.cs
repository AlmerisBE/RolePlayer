namespace RolePlayer.Core.Macros.Services;

using RolePlayer.Core.Configuration.Contracts;
using RolePlayer.Core.Configuration.Models;
using RolePlayer.Core.Macros.Contracts;
using RolePlayer.Core.Macros.Models;
using System;
using System.Collections.Generic;
using System.Linq;

public class MacroManagementService : IMacroManagementService, IDisposable {
    private IConfigurationService configService;
    private IContextManagementService contextService;

    public MacroManagementService(IConfigurationService configService, IContextManagementService contextService) {
        this.configService = configService;
        this.contextService = contextService;
        this.configService.ProfileLoaded += this.EnsureCommandIdsAreAssigned;
        this.EnsureCommandIdsAreAssigned();
    }

    public void EnsureCommandIdsAreAssigned() {
        var profile = this.configService.GetCurrentProfile();
        if (profile == null) return;

        bool changed = false;
        var allMacros = profile.Macros;

        int nextId = allMacros.Any() ? allMacros.Max(m => m.CommandId) + 1 : 1;

        foreach (var macro in allMacros) {
            if (macro.CommandId == 0) {
                macro.CommandId = nextId++;
                changed = true;
            }
        }

        if (changed) this.configService.Save();
    }

    public RoleplayMacro? GetMacroByCommandId(int commandId) {
        return this.GetMacros().FirstOrDefault(m => m.CommandId == commandId);
    }

    public IEnumerable<RoleplayMacro> GetMacros() {
        return this.configService.GetCurrentProfile().Macros;
    }

    public void CreateMacro(RoleplayMacro macro) {
        if (macro == null || string.IsNullOrWhiteSpace(macro.Name)) return;

        var macros = this.configService.GetCurrentProfile().Macros;
        macro.CommandId = macros.Any() ? macros.Max(m => m.CommandId) + 1 : 1;

        macros.Add(macro);
        this.configService.Save();
    }

    public void UpdateMacro(Guid id, string name, string content, uint iconId, bool isLocked) {
        var macro = this.configService.GetCurrentProfile().Macros.FirstOrDefault(m => m.Id == id);
        if (macro == null) return;

        macro.Name = name;
        macro.Content = content;
        macro.IconId = iconId;
        macro.IsLocked = isLocked;
        this.configService.Save();
    }

    public void DeleteMacro(Guid id) {
        var config = this.configService.GetConfig();
        var profile = this.configService.GetCurrentProfile();
        bool changed = profile.Macros.RemoveAll(m => m.Id == id) > 0;

        if (profile.Hotkeys != null && profile.Hotkeys.RemoveAll(h => h.Action.Type == ActionType.Macro && h.Action.MacroId == id) > 0)
            changed = true;

        bool hotbarsAffected = false;
        string orderKey = $"M:{id}";

        if (config?.Contexts != null) {
            foreach (var context in config.Contexts.Values) {
                changed |= context.MacroTags.Remove(id);
                changed |= context.MacroToGroupMap.Remove(id);

                foreach (var hotbar in context.Hotbars) {
                    bool removedManual = hotbar.ManualMacroIds.Remove(id);
                    bool removedOrder = hotbar.CustomOrder.RemoveAll(k => k.Equals(orderKey, StringComparison.OrdinalIgnoreCase)) > 0;
                    if (removedManual || removedOrder) {
                        changed = true;
                        hotbarsAffected = true;
                    }
                }
            }
        }

        if (changed) {
            this.configService.Save();
            if (hotbarsAffected) this.contextService.NotifyHotbarsChanged();
        }
    }

    public void AppendToMacro(Guid id, string command) {
        var macro = this.configService.GetCurrentProfile().Macros.FirstOrDefault(m => m.Id == id);

        if (macro == null || macro.IsLocked) return;

        if (string.IsNullOrEmpty(macro.Content)) macro.Content = command;
        else macro.Content += $"\n{command}";

        this.configService.Save();
    }

    public void Dispose() {
        this.configService.ProfileLoaded -= this.EnsureCommandIdsAreAssigned;
    }
}