namespace RolePlayer.Tests.Core.GameEngine.Services;

using RolePlayer.Core.GameEngine.Models;
using RolePlayer.Core.GameEngine.Services;
using Xunit;

public class CasinoLedgerServiceTests {
    [Fact]
    public void RecordRoundPayouts_AggregatesAcrossTablesAndComputesAccurateBankSummary() {
        var ledger = new CasinoLedgerService(new BetAmountParser());

        // Table 1 (Blackjack): Alice wins +20k net, Bob loses -10k net
        ledger.RecordRoundPayouts("Casino Blackjack (!bj)", new RoundPayoutEvent {
            Payouts = new[] {
                new PayoutRecord { PlayerName = "Alice", StakeAmount = 20_000, TotalPayout = 40_000, OutcomeLabel = "Win" },
                new PayoutRecord { PlayerName = "Bob", StakeAmount = 10_000, TotalPayout = 0, OutcomeLabel = "Loss" }
            }
        });

        // Table 2 (Roulette): Alice loses -5k net -> Alice net = +15k
        ledger.RecordRoundPayouts("Eorzean Roulette (!roulette)", new RoundPayoutEvent {
            Payouts = new[] {
                new PayoutRecord { PlayerName = "Alice", StakeAmount = 5_000, TotalPayout = 0, OutcomeLabel = "Loss" }
            }
        });

        var bank = ledger.GetBankSummary();
        Assert.Equal(15_000L, bank.ToPayToPlayers);
        Assert.Equal(10_000L, bank.ToCollectFromPlayers);
        Assert.Equal(0L, bank.SettledNet);
        Assert.Equal(-5_000L, bank.TotalNet);
        Assert.True(bank.HasUnsettledBalances);

        string aliceBalanceMsg = ledger.FormatPlayerBalanceMessage("Alice");
        Assert.Contains("la banque vous doit 15,000 gils", aliceBalanceMsg);
        Assert.Contains("Casino Blackjack (!bj): +20,000g", aliceBalanceMsg);
        Assert.Contains("Eorzean Roulette (!roulette): -5,000g", aliceBalanceMsg);

        string bobBalanceMsg = ledger.FormatPlayerBalanceMessage("Bob");
        Assert.Contains("vous devez 10,000 gils à la banque", bobBalanceMsg);
    }

    [Fact]
    public void RequestCashoutAndConfirmSettlement_KeepsBalanceUntilCroupierConfirmsThenArchivesHistory() {
        var ledger = new CasinoLedgerService(new BetAmountParser());

        ledger.RecordRoundPayouts("Slots (!slots)", new RoundPayoutEvent {
            Payouts = new[] {
                new PayoutRecord { PlayerName = "Claire", StakeAmount = 10_000, TotalPayout = 35_000, OutcomeLabel = "Triple" }
            }
        });

        // Player requests !cashout -> status becomes PendingCashout, balance remains +25,000g
        string cashoutMsg = ledger.RequestCashout("Claire");
        Assert.Contains("la banque vous doit 25,000 gils", cashoutMsg);

        var accountBefore = ledger.GetPlayerAccount("Claire")!;
        Assert.Equal(CasinoPlayerStatus.PendingCashout, accountBefore.Status);
        Assert.Equal(25_000L, accountBefore.CurrentBalance);

        // Croupier confirms settlement -> balance resets to 0g, archived in history, bank settledNet = -25,000g
        var settled = ledger.ConfirmSettlement("Claire");
        Assert.NotNull(settled);
        Assert.Equal(25_000L, settled!.AmountSettled);

        var accountAfter = ledger.GetPlayerAccount("Claire")!;
        Assert.Equal(0L, accountAfter.CurrentBalance);
        Assert.Equal(CasinoPlayerStatus.Settled, accountAfter.Status);
        Assert.Single(accountAfter.SettlementHistory);

        var bank = ledger.GetBankSummary();
        Assert.Equal(-25_000L, bank.SettledNet);
        Assert.Equal(-25_000L, bank.TotalNet);
        Assert.False(bank.HasUnsettledBalances);
    }

    [Fact]
    public void PvPDicePokerPot_BalancesBankNetToZero() {
        var ledger = new CasinoLedgerService(new BetAmountParser());

        ledger.RecordRoundPayouts("Dice Poker (!poker)", new RoundPayoutEvent {
            Payouts = new[] {
                new PayoutRecord { PlayerName = "Alice", StakeAmount = 50_000, TotalPayout = 100_000, OutcomeLabel = "Winner" },
                new PayoutRecord { PlayerName = "Bob", StakeAmount = 50_000, TotalPayout = 0, OutcomeLabel = "Pair" }
            }
        });

        var bank = ledger.GetBankSummary();
        Assert.Equal(0L, bank.TotalNet);
        Assert.Equal(50_000L, bank.ToCollectFromPlayers);
        Assert.Equal(50_000L, bank.ToPayToPlayers);
    }
}
