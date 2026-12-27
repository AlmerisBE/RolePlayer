namespace RolePlayer.Tests.Core.GameEngine.Services;

using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using RolePlayer.Core.GameEngine.Services;
using RolePlayer.Core.GameEngine.Services.Handlers;
using RolePlayer.Core.GameEngine.Templates;
using System.Collections.Generic;
using System.Linq;
using Xunit;

public class RecordPayoutAndTemplatesTests {
    [Fact]
    public void RecordPayoutHandler_ResolvesTokensAndEmitsPayoutsRecorded() {
        var parser = new BetAmountParser();
        var handler = new RecordPayoutHandler(parser);
        var exec = new GameActionExecutionService(new IGameActionHandler[] { handler });

        RoundPayoutEvent? capturedEvent = null;
        exec.PayoutsRecordedRequested += evt => capturedEvent = evt;

        var context = new GameSessionContext {
            CurrentEvent = new ChatGameEvent { Sender = "Nadia@Phoenix", Message = "!win" }
        };
        context.Variables["reward"] = 35_000L;
        context.ActiveBets.Add(new PlayerBet { PlayerName = "Nadia@Phoenix", Amount = 10_000L, TargetOption = "main" });

        exec.Execute(new GameActionConfig {
            ActionType = "RecordPayout",
            Parameters = new Dictionary<string, string> {
                { "Player", "{Event.Sender}" },
                { "StakeAmount", "{Bet.Amount}" },
                { "TotalPayout", "{Var.reward}" },
                { "OutcomeLabel", "Custom Win" }
            }
        }, context);

        Assert.Single(context.LastRoundPayouts);
        Assert.Equal("Nadia@Phoenix", context.LastRoundPayouts[0].PlayerName);
        Assert.Equal(10_000L, context.LastRoundPayouts[0].StakeAmount);
        Assert.Equal(35_000L, context.LastRoundPayouts[0].TotalPayout);
        Assert.Equal(25_000L, context.LastRoundPayouts[0].NetProfit);

        Assert.NotNull(capturedEvent);
        Assert.Single(capturedEvent!.Payouts);
        Assert.Equal(25_000L, capturedEvent.Payouts[0].NetProfit);
    }

    [Fact]
    public void CasinoTemplates_ExposeExpectedDefaultAliasesAndStrictDerbyDiceFilter() {
        Assert.Equal("bj", new CasinoBlackjackTemplate().Build().DefaultAlias);
        Assert.Equal("poker", new DicePokerTemplate().Build().DefaultAlias);
        Assert.Equal("roulette", new EorzeanRouletteTemplate().Build().DefaultAlias);
        Assert.Equal("slots", new EmoteSlotsTemplate().Build().DefaultAlias);

        var derby = new ChocoboDerbyTemplate().Build();
        Assert.Equal("derby", derby.DefaultAlias);

        var raceStage = derby.Stages.First(s => s.Id == "race_running");
        var diceModule = raceStage.ActiveModules.First(m => m.ModuleType == "DiceListener");
        Assert.Contains(diceModule.ConditionExpressions, c => c.Contains("Event.MaxRoll == Var.lane_count"));
    }

    [Fact]
    public void ResolveSlots777_SendsOrdinarySpinPrivatelyWhenConfiguredAndJackpotAlwaysPublic() {
        var parser = new BetAmountParser();
        var handler = new ResolveSlots777Handler(parser);
        var exec = new GameActionExecutionService(new IGameActionHandler[] { handler });

        var targeted = new List<GameBroadcastRequest>();
        exec.TargetedBroadcastRequested += req => targeted.Add(req);

        var action = new GameActionConfig {
            ActionType = "ResolveSlots777",
            Parameters = new Dictionary<string, string> {
                { "ReelSize", "7" },
                { "ReelCount", "3" },
                { "DefaultStake", "10000" },
                { "JackpotVar", "jackpot" },
                { "Audience", "PrivateToSender" }
            }
        };

        var context = new GameSessionContext();
        context.Variables["jackpot"] = 100_000L;

        // Ordinary spin [1, 2, 3] -> PrivateToSender
        foreach (int roll in new[] { 1, 2, 3 }) {
            context.CurrentEvent = new DiceRollGameEvent { Sender = "Alice", Roll = roll, MaxRoll = 7, IsLocalPlayer = true };
            context.Variables["slots_active_player"] = "Alice";
            exec.Execute(action, context);
        }

        Assert.Single(targeted);
        Assert.Equal(MessageAudience.PrivateToSender, targeted[0].Audience);
        Assert.Equal("Alice", targeted[0].TargetPlayer);

        // Jackpot spin [7, 7, 7] -> ALWAYS Public!
        targeted.Clear();
        foreach (int roll in new[] { 7, 7, 7 }) {
            context.CurrentEvent = new DiceRollGameEvent { Sender = "Alice", Roll = roll, MaxRoll = 7, IsLocalPlayer = true };
            context.Variables["slots_active_player"] = "Alice";
            exec.Execute(action, context);
        }

        Assert.Single(targeted);
        Assert.Equal(MessageAudience.Public, targeted[0].Audience);
        Assert.Contains("JACKPOT", targeted[0].Message);
    }
}
