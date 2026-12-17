namespace RolePlayer.Core.Statistics.Models;

using System;

public class EmoteUsageSummary {
    public uint EmoteId { get; init; }
    public string Name { get; init; } = string.Empty;
    public uint IconId { get; init; }
    public string Command { get; init; } = string.Empty;
    public bool IsUnlocked { get; init; }
    public bool IsModded { get; init; }
    public string ActiveModName { get; init; } = string.Empty;
    public int PlayCount { get; init; }
    public float UsageShare { get; init; }
    public TimeSpan TotalDuration { get; init; }
    public DateTime LastUsedUtc { get; init; }
}