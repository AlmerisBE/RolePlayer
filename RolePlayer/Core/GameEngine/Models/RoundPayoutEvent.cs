namespace RolePlayer.Core.GameEngine.Models;

using System;
using System.Collections.Generic;

public sealed class RoundPayoutEvent {
    public IReadOnlyList<PayoutRecord> Payouts { get; init; } = Array.Empty<PayoutRecord>();
    public long BankCommissionDelta { get; init; }
    public DateTime RecordedAtUtc { get; init; } = DateTime.UtcNow;
}
