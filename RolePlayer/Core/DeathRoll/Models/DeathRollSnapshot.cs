namespace RolePlayer.Core.DeathRoll.Models;

using System;

public class DeathRollSnapshot {
    public string LastRollerName { get; init; } = string.Empty;
    public bool IsLastRollerLocalPlayer { get; init; }
    public int LastRoll { get; init; }
    public int CurrentMaxRoll { get; init; }
    public int NextRollLimit { get; init; }
    public int TurnCount { get; init; }
    public bool IsGameOver { get; init; }
    public bool LocalPlayerParticipated { get; init; }
    public DateTime UpdatedAtUtc { get; init; }
}