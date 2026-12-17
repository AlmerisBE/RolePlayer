namespace RolePlayer.Tests.Core.GameEngine.Services;

using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using RolePlayer.Core.GameEngine.Services;
using RolePlayer.Core.GameEngine.Services.Handlers;
using System.Collections.Generic;
using System.Linq;
using Xunit;

public class DicePokerHandlerTests {
    private static GameActionExecutionService CreateExecutionService(out List<string> broadcasts) {
        var parser = new BetAmountParser();
        var handlers = new List<IGameActionHandler> {
            new PlaceBetHandler(parser),
            new ClearBetsHandler(),
            new ResolveDicePokerHandler(parser)
        };

        var exec = new GameActionExecutionService(handlers);
        var captured = new List<string>();
        exec.BroadcastRequested += msg => captured.Add(msg);
        broadcasts = captured;
        return exec;
    }

    [Fact]
    public void ResolveDicePoker_SupportsSelectiveRerollHandRankingAndPotSettlement() {
        var exec = CreateExecutionService(out var broadcasts);
        var context = new GameSessionContext();

        var placeBet = new GameActionConfig {
            ActionType = "PlaceBet",
            Parameters = new Dictionary<string, string> { { "RequireTarget", "false" }, { "ReplaceExisting", "true" } }
        };

        context.CurrentEvent = new ChatGameEvent { Sender = "Alice", Message = "!bet 50k" };
        exec.Execute(placeBet, context);

        context.CurrentEvent = new ChatGameEvent { Sender = "Bob", Message = "!bet 50k" };
        exec.Execute(placeBet, context);

        var initAction = new GameActionConfig {
            ActionType = "ResolveDicePoker",
            Parameters = new Dictionary<string, string> { { "Mode", "InitRound" }, { "HandSize", "5" } }
        };
        exec.Execute(initAction, context);

        var rollAction = new GameActionConfig {
            ActionType = "ResolveDicePoker",
            Parameters = new Dictionary<string, string> { { "Mode", "RollDice" }, { "DiceSides", "6" }, { "HandSize", "5" } }
        };

        // Alice rolls [4, 4, 2, 5, 6] (Pair of 4s), then rerolls slots 3 and 4 to get [4, 4, 4, 4, 6] (Four 4s)
        int[] aliceInitial = { 4, 4, 2, 5, 6 };
        foreach (int r in aliceInitial) {
            context.CurrentEvent = new DiceRollGameEvent { Sender = "Alice", Roll = r, MaxRoll = 6 };
            exec.Execute(rollAction, context);
        }

        context.CurrentEvent = new ChatGameEvent { Sender = "Alice", Message = "!reroll 3 4" };
        exec.Execute(new GameActionConfig {
            ActionType = "ResolveDicePoker",
            Parameters = new Dictionary<string, string> { { "Mode", "RequestReroll" }, { "HandSize", "5" } }
        }, context);

        context.CurrentEvent = new DiceRollGameEvent { Sender = "Alice", Roll = 4, MaxRoll = 6 };
        exec.Execute(rollAction, context);
        context.CurrentEvent = new DiceRollGameEvent { Sender = "Alice", Roll = 4, MaxRoll = 6 };
        exec.Execute(rollAction, context);

        // Bob rolls Full House [6, 6, 6, 2, 2] and stands
        int[] bobHand = { 6, 6, 6, 2, 2 };
        foreach (int r in bobHand) {
            context.CurrentEvent = new DiceRollGameEvent { Sender = "Bob", Roll = r, MaxRoll = 6 };
            exec.Execute(rollAction, context);
        }

        context.CurrentEvent = new ChatGameEvent { Sender = "Bob", Message = "!stand" };
        exec.Execute(new GameActionConfig {
            ActionType = "ResolveDicePoker",
            Parameters = new Dictionary<string, string> { { "Mode", "Stand" } }
        }, context);

        // Settle: Alice's Four of a Kind (Rank 6) beats Bob's Full House (Rank 5) and wins 100,000g pot
        exec.Execute(new GameActionConfig {
            ActionType = "ResolveDicePoker",
            Parameters = new Dictionary<string, string> { { "Mode", "Settle" } }
        }, context);

        Assert.Empty(context.ActiveBets);
        Assert.Equal(2, context.LastRoundPayouts.Count);
        Assert.Equal(100_000L, context.LastRoundPayouts.First(p => p.PlayerName == "Alice").TotalPayout);
        Assert.Equal(0L, context.LastRoundPayouts.First(p => p.PlayerName == "Bob").TotalPayout);
        Assert.NotEmpty(broadcasts);
    }
}