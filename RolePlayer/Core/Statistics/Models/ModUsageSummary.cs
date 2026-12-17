namespace RolePlayer.Core.Statistics.Models;

using System;

public class ModUsageSummary {
    public string ModName { get; init; } = string.Empty;
    public int PlayCount { get; init; }
    public float UsageShare { get; init; }
    public int DistinctEmotesCount { get; init; }
    public TimeSpan TotalDuration { get; init; }
    public DateTime LastUsedUtc { get; init; }
}