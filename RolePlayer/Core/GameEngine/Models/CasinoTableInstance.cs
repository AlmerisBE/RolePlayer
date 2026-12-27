namespace RolePlayer.Core.GameEngine.Models;

using RolePlayer.Core.GameEngine.Contracts;
using System;
using System.Collections.Generic;

public sealed class CasinoRoundHistoryEntry {
    public int RoundNumber { get; init; }
    public DateTime RecordedAtUtc { get; init; } = DateTime.UtcNow;
    public IReadOnlyList<PayoutRecord> Payouts { get; init; } = Array.Empty<PayoutRecord>();
    public long BankCommissionDelta { get; init; }
}

public sealed class CasinoTableMessageEntry {
    public DateTime TimestampUtc { get; init; } = DateTime.UtcNow;
    public MessageAudience Audience { get; init; } = MessageAudience.Public;
    public string TargetPlayer { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
}

public sealed class CasinoTableInstance {
    public const int MaxMessageLogEntries = 50;
    public const int MaxRoundHistoryEntries = 30;

    public Guid TableId { get; init; } = Guid.NewGuid();
    public string Alias { get; set; } = string.Empty;
    public GameDefinition Game { get; set; } = new();
    public IGameEngine? Engine { get; set; }
    public SessionState State { get; set; } = SessionState.Inactive;
    public bool IsPaused { get; set; }

    public List<CasinoRoundHistoryEntry> RoundHistory { get; } = new();
    public List<CasinoTableMessageEntry> MessageLog { get; } = new();

    public string DisplayLabel => $"{this.Game.Name} (!{this.Alias})";

    public long TotalBetPool {
        get {
            if (this.Engine == null) return 0L;
            long sum = 0L;
            var bets = this.Engine.ActiveBets;
            for (int i = 0; i < bets.Count; i++) sum += bets[i].Amount;
            return sum;
        }
    }

    public void AppendMessageLog(GameBroadcastRequest request) {
        if (this.MessageLog.Count >= MaxMessageLogEntries) this.MessageLog.RemoveAt(0);
        this.MessageLog.Add(new CasinoTableMessageEntry {
            TimestampUtc = DateTime.UtcNow,
            Audience = request.Audience,
            TargetPlayer = request.TargetPlayer,
            Message = request.Message
        });
    }

    public void AppendRoundHistory(RoundPayoutEvent payoutEvent) {
        if (this.RoundHistory.Count >= MaxRoundHistoryEntries) this.RoundHistory.RemoveAt(0);
        this.RoundHistory.Add(new CasinoRoundHistoryEntry {
            RoundNumber = this.RoundHistory.Count + 1,
            RecordedAtUtc = payoutEvent.RecordedAtUtc,
            Payouts = payoutEvent.Payouts,
            BankCommissionDelta = payoutEvent.BankCommissionDelta
        });
    }
}
