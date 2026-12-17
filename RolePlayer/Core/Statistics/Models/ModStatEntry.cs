namespace RolePlayer.Core.Statistics.Models;

using System;
using System.Collections.Generic;

[Serializable]
public class ModStatEntry {
    public string ModName { get; set; } = string.Empty;
    public int PlayCount { get; set; }
    public double TotalDurationSeconds { get; set; }
    public DateTime LastUsedUtc { get; set; }
    public HashSet<uint> UsedEmoteIds { get; set; } = new();
}