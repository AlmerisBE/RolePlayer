namespace RolePlayer.Core.GameEngine.Services;

using RolePlayer.Core.GameEngine.Contracts;
using System;
using System.Collections.Generic;

public class HostDiceCoordinator : IHostDiceCoordinator {
    private sealed record PendingHostRoll(Guid TableId, int ExpectedMaxRoll);

    private readonly object syncLock = new();
    private readonly LinkedList<PendingHostRoll> queue = new();

    public int PendingCount {
        get {
            lock (this.syncLock) return this.queue.Count;
        }
    }

    public void EnqueueHostRoll(Guid tableId, int expectedMaxRoll, int count = 1) {
        if (tableId == Guid.Empty || count <= 0) return;

        lock (this.syncLock) {
            for (int i = 0; i < count; i++) {
                this.queue.AddLast(new PendingHostRoll(tableId, expectedMaxRoll));
            }
        }
    }

    public bool TryConsumeHostRoll(int actualMaxRoll, out Guid tableId) {
        lock (this.syncLock) {
            var node = this.queue.First;
            while (node != null) {
                if (node.Value.ExpectedMaxRoll == actualMaxRoll) {
                    tableId = node.Value.TableId;
                    this.queue.Remove(node);
                    return true;
                }
                node = node.Next;
            }
        }

        tableId = Guid.Empty;
        return false;
    }

    public void ClearTable(Guid tableId) {
        lock (this.syncLock) {
            var node = this.queue.First;
            while (node != null) {
                var next = node.Next;
                if (node.Value.TableId == tableId) this.queue.Remove(node);
                node = next;
            }
        }
    }

    public void ClearAll() {
        lock (this.syncLock) this.queue.Clear();
    }
}
