namespace RolePlayer.Core.Emotes.Models;

using System;

public class TargetEmoteSnapshot {
    public ulong TargetObjectId { get; init; }
    public string TargetName { get; init; } = string.Empty;
    public bool IsPlayer { get; init; }
    public uint EmoteId { get; init; }
    public string EmoteName { get; init; } = string.Empty;
    public uint IconId { get; init; }
    public string Category { get; init; } = string.Empty;
    public string LocalizedCommand { get; init; } = string.Empty;
    public string EnglishCommand { get; init; } = string.Empty;
    public bool IsUnlockedForLocalPlayer { get; init; }
    public bool IsUnlockable { get; init; }
    public string UnlockRequirement { get; init; } = string.Empty;
    public DateTime StartedAtUtc { get; init; }

    public bool HasActiveEmote => this.EmoteId != 0;
}