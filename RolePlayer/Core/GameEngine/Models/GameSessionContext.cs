namespace RolePlayer.Core.GameEngine.Models;

using System;
using System.Collections.Generic;

public class GameSessionContext {
    public Dictionary<string, object> Variables { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> Participants { get; } = new();
    public List<PlayerBet> ActiveBets { get; } = new();
    public List<PayoutRecord> LastRoundPayouts { get; } = new();

    public long TotalPoolAmount {
        get {
            long total = 0L;
            for (int i = 0; i < this.ActiveBets.Count; i++) total += this.ActiveBets[i].Amount;
            return total;
        }
    }

    public GameChatChannel BroadcastChannel { get; set; } = GameChatChannel.Say;
    public GameMessageLanguage MessageLanguage { get; set; } = GameMessageLanguage.English;
    public GameEvent? CurrentEvent { get; set; }
}