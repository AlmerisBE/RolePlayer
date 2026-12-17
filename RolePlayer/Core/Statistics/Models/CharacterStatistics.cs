namespace RolePlayer.Core.Statistics.Models;

using System;
using System.Collections.Generic;

[Serializable]
public class CharacterStatistics {
    public int TotalEmotePlays { get; set; }
    public int TotalModdedPlays { get; set; }
    public Dictionary<uint, EmoteStatEntry> Emotes { get; set; } = new();
    public Dictionary<string, ModStatEntry> Mods { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}