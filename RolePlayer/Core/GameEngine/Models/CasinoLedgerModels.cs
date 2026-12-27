namespace RolePlayer.Core.GameEngine.Models;

using System;
using System.Collections.Generic;

public enum CasinoPlayerStatus {
    InGame,
    PendingCashout,
    Settled
}

public sealed class CasinoSettlementRecord {
    public string PlayerName { get; init; } = string.Empty;
    public long AmountSettled { get; init; }
    public DateTime SettledAtUtc { get; init; } = DateTime.UtcNow;
    public IReadOnlyDictionary<string, long> BreakdownSnapshot { get; init; } = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
}

public sealed class CasinoPlayerAccount {
    public string PlayerName { get; init; } = string.Empty;
    public long CurrentBalance { get; set; }
    public CasinoPlayerStatus Status { get; set; } = CasinoPlayerStatus.InGame;
    public Dictionary<string, long> BreakdownByTable { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<CasinoSettlementRecord> SettlementHistory { get; } = new();
    public long TotalHistoricalNet { get; set; }
    public DateTime LastActivityUtc { get; set; } = DateTime.UtcNow;
}

public sealed class CasinoBankSummary {
    public long TotalNet { get; init; }
    public long SettledNet { get; init; }
    public long ToCollectFromPlayers { get; init; }
    public long ToPayToPlayers { get; init; }
    public long TotalHouseCommission { get; init; }
    public bool HasUnsettledBalances => this.ToCollectFromPlayers > 0 || this.ToPayToPlayers > 0;
}
