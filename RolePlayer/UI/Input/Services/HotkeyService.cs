namespace RolePlayer.UI.Input.Services;

using Dalamud.Bindings.ImGui;
using Dalamud.Game.ClientState.Keys;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.UI;
using Microsoft.Extensions.DependencyInjection;
using RolePlayer.Core.Configuration.Contracts;
using RolePlayer.Core.Configuration.Models;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.Core.Logging.Contracts;
using RolePlayer.Core.Macros.Contracts;
using RolePlayer.UI.Input.Contracts;
using System;
using System.Collections.Generic;
using System.Linq;

public class HotkeyService : IHotkeyService, IDisposable {
    private IKeyState keyState;
    private IDalamudPluginInterface pluginInterface;
    private IConfigurationService configService;
    private IEmoteExecutionService emoteExecution;
    private IMacroExecutionService macroExecution;
    private IMacroManagementService macroManagement;
    private ILoggerService? logger;

    private HashSet<VirtualKey> pressedKeys = new();
    private List<VirtualKey> releasedKeysBuffer = new();
    private Dictionary<uint, KeyCombination> emoteKeyLookup = new();
    private Dictionary<Guid, KeyCombination> macroKeyLookup = new();
    private CharacterProfile? indexedProfile;
    private int indexedBindingCount = -1;

    private bool mainUiKeyPressed = false;
    private bool isSuspended = false;

    public event Action? OnHotkeyPressed;

    [ActivatorUtilitiesConstructor]
    public HotkeyService(
        IKeyState keyState,
        IDalamudPluginInterface pluginInterface,
        IConfigurationService configService,
        IEmoteExecutionService emoteExecution,
        IMacroExecutionService macroExecution,
        IMacroManagementService macroManagement,
        ILoggerService? logger = null) {

        this.keyState = keyState;
        this.pluginInterface = pluginInterface;
        this.configService = configService;
        this.emoteExecution = emoteExecution;
        this.macroExecution = macroExecution;
        this.macroManagement = macroManagement;
        this.logger = logger;

        this.configService.ProfileLoaded += this.InvalidateLookupCache;
        this.pluginInterface.UiBuilder.Draw += this.OnDraw;
    }

    public void Suspend() {
        this.isSuspended = true;
    }

    public void Resume() {
        this.isSuspended = false;
        this.pressedKeys.Clear();

        foreach (var key in this.keyState.GetValidVirtualKeys())
            if (this.keyState[key]) this.pressedKeys.Add(key);

        var config = this.configService.GetConfig();
        this.mainUiKeyPressed = config.Hotkey != 0 && this.keyState[config.Hotkey];
    }

    public void RegisterHotkey(KeyCombination key, ActionReference action) {
        var profile = this.configService.GetCurrentProfile();
        profile.Hotkeys.RemoveAll(h => h.Action.Equals(action));

        var existing = profile.Hotkeys.FirstOrDefault(h => h.Key.Equals(key));

        if (existing != null) existing.Action = action;
        else profile.Hotkeys.Add(new HotkeyBinding { Key = key, Action = action });

        this.RebuildLookupCache(profile);
        this.configService.Save();

        if (this.keyState[key.Key]) this.pressedKeys.Add(key.Key);
    }

    public void UnregisterHotkey(KeyCombination key) {
        var profile = this.configService.GetCurrentProfile();
        if (profile.Hotkeys.RemoveAll(h => h.Key.Equals(key)) > 0) {
            this.RebuildLookupCache(profile);
            this.configService.Save();
        }
    }

    public KeyCombination? GetAssignedKey(ActionReference action) {
        if (action == null) return null;
        return action.Type == ActionType.Emote
            ? this.GetAssignedKeyForEmote(action.EmoteId)
            : this.GetAssignedKeyForMacro(action.MacroId);
    }

    public KeyCombination? GetAssignedKeyForEmote(uint emoteId) {
        this.EnsureLookupCacheCurrent();
        return this.emoteKeyLookup.TryGetValue(emoteId, out var key) ? key : null;
    }

    public KeyCombination? GetAssignedKeyForMacro(Guid macroId) {
        this.EnsureLookupCacheCurrent();
        return this.macroKeyLookup.TryGetValue(macroId, out var key) ? key : null;
    }

    public ActionReference? GetAssignedAction(KeyCombination key) {
        var profile = this.configService.GetCurrentProfile();
        return profile.Hotkeys.FirstOrDefault(h => h.Key.Equals(key))?.Action;
    }

    private void InvalidateLookupCache() {
        this.indexedProfile = null;
        this.indexedBindingCount = -1;
    }

    private void EnsureLookupCacheCurrent() {
        var profile = this.configService.GetCurrentProfile();
        if (ReferenceEquals(profile, this.indexedProfile) && profile.Hotkeys.Count == this.indexedBindingCount)
            return;

        this.RebuildLookupCache(profile);
    }

    private void RebuildLookupCache(CharacterProfile profile) {
        this.emoteKeyLookup.Clear();
        this.macroKeyLookup.Clear();

        foreach (var binding in profile.Hotkeys) {
            if (binding.Action.Type == ActionType.Emote && binding.Action.EmoteId != 0)
                this.emoteKeyLookup[binding.Action.EmoteId] = binding.Key;
            else if (binding.Action.Type == ActionType.Macro && binding.Action.MacroId != Guid.Empty)
                this.macroKeyLookup[binding.Action.MacroId] = binding.Key;
        }

        this.indexedProfile = profile;
        this.indexedBindingCount = profile.Hotkeys.Count;
    }

    private unsafe bool IsInputFocused() {
        try {
            if (ImGui.GetIO().WantTextInput) return true;

            var uiModule = UIModule.Instance();
            if (uiModule != null) {
                var raptureAtkModule = uiModule->GetRaptureAtkModule();
                if (raptureAtkModule != null && raptureAtkModule->AtkModule.IsTextInputActive()) return true;
            }
        }
        catch (Exception ex) {
            this.logger?.Verbose($"[HotkeyService] Failed to inspect native text input focus: {ex.Message}");
        }

        return false;
    }

    private void OnDraw() {
        if (this.IsInputFocused() || this.isSuspended) {
            this.CleanupPressedKeys();
            return;
        }

        this.CheckMainUiHotkey();
        this.CheckActionHotkeys();
        this.CleanupPressedKeys();
    }

    private void CheckMainUiHotkey() {
        var config = this.configService.GetConfig();
        if (config.Hotkey == 0) return;

        bool isCtrl = this.keyState[VirtualKey.CONTROL];
        bool isShift = this.keyState[VirtualKey.SHIFT];
        bool isAlt = this.keyState[VirtualKey.MENU];

        if (config.HotkeyCtrl == isCtrl && config.HotkeyShift == isShift && config.HotkeyAlt == isAlt) {
            bool isKeyDown = this.keyState[config.Hotkey];

            if (isKeyDown && !this.mainUiKeyPressed) {
                this.OnHotkeyPressed?.Invoke();
                this.mainUiKeyPressed = true;
            }
            else if (!isKeyDown) this.mainUiKeyPressed = false;
        }
        else this.mainUiKeyPressed = false;
    }

    private void CheckActionHotkeys() {
        var profile = this.configService.GetCurrentProfile();
        if (profile.Hotkeys.Count == 0) return;

        bool isCtrl = this.keyState[VirtualKey.CONTROL];
        bool isShift = this.keyState[VirtualKey.SHIFT];
        bool isAlt = this.keyState[VirtualKey.MENU];

        foreach (var binding in profile.Hotkeys) {
            if (binding.Key.Ctrl != isCtrl || binding.Key.Shift != isShift || binding.Key.Alt != isAlt) continue;

            bool isKeyDown = this.keyState[binding.Key.Key];
            if (isKeyDown && this.pressedKeys.Add(binding.Key.Key))
                this.ExecuteAction(binding.Action);
        }
    }

    private void ExecuteAction(ActionReference action) {
        if (action.Type == ActionType.Emote)
            this.emoteExecution.ExecuteEmote(action.EmoteId);
        else if (action.Type == ActionType.Macro) {
            foreach (var macro in this.macroManagement.GetMacros()) {
                if (macro.Id == action.MacroId) {
                    this.macroExecution.Execute(macro);
                    break;
                }
            }
        }
    }

    private void CleanupPressedKeys() {
        if (this.pressedKeys.Count == 0) return;

        this.releasedKeysBuffer.Clear();
        foreach (var key in this.pressedKeys)
            if (!this.keyState[key]) this.releasedKeysBuffer.Add(key);

        for (int i = 0; i < this.releasedKeysBuffer.Count; i++)
            this.pressedKeys.Remove(this.releasedKeysBuffer[i]);

        this.releasedKeysBuffer.Clear();
    }

    public void Dispose() {
        this.configService.ProfileLoaded -= this.InvalidateLookupCache;
        this.pluginInterface.UiBuilder.Draw -= this.OnDraw;
    }
}