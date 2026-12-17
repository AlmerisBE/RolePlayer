namespace RolePlayer.Core.Statistics.Models;

using System;

[Serializable]
public class EmoteStatEntry {
    public uint EmoteId { get; set; }
    public int PlayCount { get; set; }
    public double TotalDurationSeconds { get; set; }
    public DateTime LastUsedUtc { get; set; }
}