namespace RolePlayer.Tests.Core.GameEngine.Services;

using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using RolePlayer.Core.GameEngine.Services;
using RolePlayer.Core.GameEngine.Services.Handlers;
using System.Collections.Generic;
using System.Linq;
using Xunit;

public class BlackjackAndDerbyHandlersTests {
    private static GameActionExecutionService CreateExecutionService(out List<string> broadcasts) {
        var parser = new BetAmountParser();
        var handlers = new List<IGameActionHandler> {
            new PlaceBetHandler(parser),
            new ClearBetsHandler(),
            new ResolveCasinoBlackjackHandler(parser),
            new InitChocoboDerbyHandler(),
            new AdvanceChocoboDerbyHandler(parser)
        };

        var exec = new GameActionExecutionService(handlers);
        var captured = new List<string>();
        exec.BroadcastRequested += msg => captured.Add(msg);
        broadcasts = captured;
        return exec;
    }

    [Fact]
    public void ResolveCasinoBlackjack_EvaluatesSoftAceDoubleDownDealerTurnAndPayouts() {
        var exec = CreateExecutionService(out var broadcasts);
        var context = new GameSessionContext();

        var placeBet = new GameActionConfig {
            ActionType = "PlaceBet",
            Parameters = new Dictionary<string, string> { { "RequireTarget", "false" }, { "ReplaceExisting", "true" } }
        };

        context.CurrentEvent = new ChatGameEvent { Sender = "Alice", Message = "!bet 10k" };
        exec.Execute(placeBet, context);

        context.CurrentEvent = new ChatGameEvent { Sender = "Bob", Message = "!bet 20k" };
        exec.Execute(placeBet, context);

        var initAction = new GameActionConfig {
            ActionType = "ResolveCasinoBlackjack",
            Parameters = new Dictionary<string, string> { { "Mode", "InitRound" } }
        };
        exec.Execute(initAction, context);

        var hitAction = new GameActionConfig {
            ActionType = "ResolveCasinoBlackjack",
            Parameters = new Dictionary<string, string> { { "Mode", "PlayerHit" } }
        };
        var doubleAction = new GameActionConfig {
            ActionType = "ResolveCasinoBlackjack",
            Parameters = new Dictionary<string, string> { { "Mode", "PlayerDouble" } }
        };

        context.CurrentEvent = new DiceRollGameEvent { Sender = "Alice", Roll = 1, MaxRoll = 13 };
        exec.Execute(hitAction, context);
        context.CurrentEvent = new DiceRollGameEvent { Sender = "Alice", Roll = 9, MaxRoll = 13 };
        exec.Execute(hitAction, context);
        Assert.Equal(20, context.Variables["bj_last_total"]);

        context.CurrentEvent = new ChatGameEvent { Sender = "Alice", Message = "!stand" };
        exec.Execute(new GameActionConfig {
            ActionType = "ResolveCasinoBlackjack",
            Parameters = new Dictionary<string, string> { { "Mode", "PlayerStand" } }
        }, context);

        context.CurrentEvent = new DiceRollGameEvent { Sender = "Bob", Roll = 8, MaxRoll = 13 };
        exec.Execute(hitAction, context);
        context.CurrentEvent = new DiceRollGameEvent { Sender = "Bob", Roll = 3, MaxRoll = 13 };
        exec.Execute(hitAction, context);
        context.CurrentEvent = new DiceRollGameEvent { Sender = "Bob", Roll = 7, MaxRoll = 13 };
        exec.Execute(doubleAction, context);
        Assert.Equal(18, context.Variables["bj_last_total"]);

        var dealerDraw = new GameActionConfig {
            ActionType = "ResolveCasinoBlackjack",
            Parameters = new Dictionary<string, string> { { "Mode", "DealerDraw" } }
        };
        context.CurrentEvent = new DiceRollGameEvent { Sender = "Dealer", Roll = 10, MaxRoll = 13, IsLocalPlayer = true };
        exec.Execute(dealerDraw, context);
        context.CurrentEvent = new DiceRollGameEvent { Sender = "Dealer", Roll = 9, MaxRoll = 13, IsLocalPlayer = true };
        exec.Execute(dealerDraw, context);

        var settleAction = new GameActionConfig {
            ActionType = "ResolveCasinoBlackjack",
            Parameters = new Dictionary<string, string> {
                { "Mode", "Settle" },
                { "BlackjackMultiplier", "2.5" },
                { "WinMultiplier", "2.0" },
                { "PushMultiplier", "1.0" }
            }
        };
        exec.Execute(settleAction, context);

        var alicePayout = context.LastRoundPayouts.First(p => p.PlayerName == "Alice");
        var bobPayout = context.LastRoundPayouts.First(p => p.PlayerName == "Bob");

        Assert.Equal(20_000L, alicePayout.TotalPayout);
        Assert.Equal(0L, bobPayout.TotalPayout);
        Assert.Equal(40_000L, bobPayout.StakeAmount);
        Assert.NotEmpty(broadcasts);
    }

    [Fact]
    public void ChocoboDerby_AdvancesRacersToFinishAndDistributesPariMutuelPool() {
        var exec = CreateExecutionService(out var broadcasts);
        var context = new GameSessionContext();

        exec.Execute(new GameActionConfig {
            ActionType = "InitChocoboDerby",
            Parameters = new Dictionary<string, string> {
                { "LaneCount", "2" },
                { "TrackLength", "4" },
                { "RacerNames", "Swiftwing, Ironhoof" }
            }
        }, context);

        var placeBet = new GameActionConfig {
            ActionType = "PlaceBet",
            Parameters = new Dictionary<string, string> { { "RequireTarget", "true" } }
        };

        context.CurrentEvent = new ChatGameEvent { Sender = "Alice", Message = "!bet 100k 1" };
        exec.Execute(placeBet, context);
        context.CurrentEvent = new ChatGameEvent { Sender = "Bob", Message = "!bet 100k 1" };
        exec.Execute(placeBet, context);
        context.CurrentEvent = new ChatGameEvent { Sender = "Claire", Message = "!bet 100k 2" };
        exec.Execute(placeBet, context);

        var advanceAction = new GameActionConfig {
            ActionType = "AdvanceChocoboDerby",
            Parameters = new Dictionary<string, string> { { "TrackLength", "4" }, { "StepSize", "1" } }
        };

        context.CurrentEvent = new DiceRollGameEvent { Sender = "Host", Roll = 1, MaxRoll = 2, IsLocalPlayer = true };
        for (int i = 0; i < 4; i++) exec.Execute(advanceAction, context);

        Assert.Equal(true, context.Variables["derby_has_winner"]);
        Assert.Equal("Swiftwing", context.Variables["derby_winner_name"]);
        Assert.Empty(context.ActiveBets);

        Assert.Equal(150_000L, context.LastRoundPayouts.First(p => p.PlayerName == "Alice").TotalPayout);
        Assert.Equal(150_000L, context.LastRoundPayouts.First(p => p.PlayerName == "Bob").TotalPayout);
        Assert.Equal(0L, context.LastRoundPayouts.First(p => p.PlayerName == "Claire").TotalPayout);
        Assert.Contains("Swiftwing", broadcasts.Last());
    }
}