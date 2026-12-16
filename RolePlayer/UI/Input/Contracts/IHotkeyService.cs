namespace RolePlayer.UI.Input.Contracts;

using RolePlayer.Core.Configuration.Models;
using System;

public interface IHotkeyService {
    event Action? OnHotkeyPressed;

    void RegisterHotkey(KeyCombination key, ActionReference action);
    void UnregisterHotkey(KeyCombination key);
    KeyCombination? GetAssignedKey(ActionReference action);
    KeyCombination? GetAssignedKeyForEmote(uint emoteId);
    KeyCombination? GetAssignedKeyForMacro(Guid macroId);
    ActionReference? GetAssignedAction(KeyCombination key);

    void Suspend();
    void Resume();
}