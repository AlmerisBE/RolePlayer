namespace RolePlayer.Core.DeathRoll.Models;

public readonly record struct DiceRollObservation(
    string SenderName,
    bool IsLocalPlayer,
    int Roll,
    int MaxRoll);