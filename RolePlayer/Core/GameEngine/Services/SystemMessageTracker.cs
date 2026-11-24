namespace RolePlayer.Core.GameEngine.Services;

using RolePlayer.Core.GameEngine.Contracts;
using System;
using System.Collections.Concurrent;
using System.Linq;

public class SystemMessageTracker : ISystemMessageTracker {
    private ConcurrentQueue<string> trackedMessages = new();
    private const int MaxTrackedMessages = 50;

    public void TrackMessage(string message) {
        if (string.IsNullOrWhiteSpace(message)) return;

        this.trackedMessages.Enqueue(message.Trim());

        while (this.trackedMessages.Count > MaxTrackedMessages) {
            this.trackedMessages.TryDequeue(out _);
        }
    }

    public bool IsSystemMessage(string message) {
        if (string.IsNullOrWhiteSpace(message)) return false;

        string cleanMessage = message.Trim();
        return this.trackedMessages.Any(m => m.Equals(cleanMessage, StringComparison.OrdinalIgnoreCase));
    }
}