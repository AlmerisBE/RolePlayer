namespace RolePlayer.Core.GameEngine.Models;

public class PayoutRecord {
    public string PlayerName { get; init; } = string.Empty;
    public string BetDescription { get; init; } = string.Empty;
    public long StakeAmount { get; init; }
    public long TotalPayout { get; init; }
    public long NetProfit => this.TotalPayout - this.StakeAmount;
    public string OutcomeLabel { get; init; } = string.Empty;
}