namespace RolePlayer.Core.Emotes.Models;

using System;

public class ActiveEmoteSnapshot {
    public uint EmoteId { get; init; }
    public string Name { get; init; } = string.Empty;
    public uint IconId { get; init; }
    public string Category { get; init; } = string.Empty;
    public string LocalizedCommand { get; init; } = string.Empty;
    public string EnglishCommand { get; init; } = string.Empty;
    public bool IsUnlocked { get; init; }
    public bool IsModded { get; init; }
    public string ModName { get; init; } = string.Empty;
    public bool HasVariations { get; init; }
    public DateTime StartedAtUtc { get; init; }
}