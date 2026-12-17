namespace RolePlayer.Core.GameEngine.Models;

using System;

public class PlayerBet {
    public string PlayerName { get; init; } = string.Empty;
    public long Amount { get; set; }
    public string TargetOption { get; init; } = string.Empty;
    public DateTime PlacedAtUtc { get; init; } = DateTime.UtcNow;
}