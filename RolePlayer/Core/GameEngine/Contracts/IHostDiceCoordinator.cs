namespace RolePlayer.Core.GameEngine.Contracts;

using System;

public interface IHostDiceCoordinator {
    int PendingCount { get; }
    void EnqueueHostRoll(Guid tableId, int expectedMaxRoll, int count = 1);
    bool TryConsumeHostRoll(int actualMaxRoll, out Guid tableId);
    void ClearTable(Guid tableId);
    void ClearAll();
}
