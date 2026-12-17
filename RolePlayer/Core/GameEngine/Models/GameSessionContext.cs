namespace RolePlayer.Core.GameEngine.Models;

using System;
using System.Collections.Generic;
using System.Linq;

public class GameSessionContext {
    public Dictionary<string, object> Variables { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> Participants { get; } = new();
    public List<PlayerBet> ActiveBets { get; } = new();
    public List<PayoutRecord> LastRoundPayouts { get; } = new();
    public long TotalPoolAmount => this.ActiveBets.Sum(b => b.Amount);
    public GameEvent? CurrentEvent { get; set; }
}