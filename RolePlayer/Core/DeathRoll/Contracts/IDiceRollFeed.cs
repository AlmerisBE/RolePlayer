namespace RolePlayer.Core.DeathRoll.Contracts;

using RolePlayer.Core.DeathRoll.Models;
using System;

public interface IDiceRollFeed {
    event Action<DiceRollObservation>? DiceRolled;
}