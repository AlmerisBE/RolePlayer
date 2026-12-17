namespace RolePlayer.Core.DeathRoll.Contracts;

using RolePlayer.Core.DeathRoll.Models;
using System;

public interface IDeathRollService {
    event Action<DeathRollSnapshot?>? StateChanged;
    DeathRollSnapshot? CurrentState { get; }
    int DefaultMaxRoll { get; }

    void RollNext();
    void StartNewRoll(int? customMax = null);
    void Reset();
}