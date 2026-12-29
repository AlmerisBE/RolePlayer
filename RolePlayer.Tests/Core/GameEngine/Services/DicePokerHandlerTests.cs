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

    [Fact]
    public void ResolveDicePoker_HighCardWinsWithFullKickersAndAppliesHouseRake() {
        var exec = CreateExecutionService(out var broadcasts);
        RoundPayoutEvent? recorded = null;
        exec.PayoutsRecordedRequested += evt => recorded = evt;

        var context = new GameSessionContext();
        var placeBet = new GameActionConfig {
            ActionType = "PlaceBet",
            Parameters = new Dictionary<string, string> { { "RequireTarget", "false" }, { "ReplaceExisting", "true" } }
        };

        context.CurrentEvent = new ChatGameEvent { Sender = "Alice", Message = "!bet 10k" };
        exec.Execute(placeBet, context);
        context.CurrentEvent = new ChatGameEvent { Sender = "Bob", Message = "!bet 10k" };
        exec.Execute(placeBet, context);

        exec.Execute(new GameActionConfig {
            ActionType = "ResolveDicePoker",
            Parameters = new Dictionary<string, string> { { "Mode", "InitRound" }, { "HandSize", "5" } }
        }, context);

        var rollAction = new GameActionConfig {
            ActionType = "ResolveDicePoker",
            Parameters = new Dictionary<string, string> { { "Mode", "RollDice" }, { "DiceSides", "6" }, { "HandSize", "5" } }
        };

        // Alice: [6, 5, 4, 2, 1] (6 High, 3rd kicker = 4) vs Bob: [6, 5, 3, 2, 1] (6 High, 3rd kicker = 3)
        foreach (int r in new[] { 6, 5, 4, 2, 1 }) {
            context.CurrentEvent = new DiceRollGameEvent { Sender = "Alice", Roll = r, MaxRoll = 6 };
            exec.Execute(rollAction, context);
        }
        foreach (int r in new[] { 6, 5, 3, 2, 1 }) {
            context.CurrentEvent = new DiceRollGameEvent { Sender = "Bob", Roll = r, MaxRoll = 6 };
            exec.Execute(rollAction, context);
        }

        exec.Execute(new GameActionConfig {
            ActionType = "ResolveDicePoker",
            Parameters = new Dictionary<string, string> { { "Mode", "Settle" }, { "HouseRakePercent", "10" } }
        }, context);

        Assert.NotNull(recorded);
        Assert.Equal(2_000L, recorded!.BankCommissionDelta);
        Assert.Equal(18_000L, context.LastRoundPayouts.First(p => p.PlayerName == "Alice").TotalPayout);
        Assert.Equal(0L, context.LastRoundPayouts.First(p => p.PlayerName == "Bob").TotalPayout);
        Assert.Contains("Alice (6 High)", broadcasts.Last());
    }

    [Fact]
    public void ResolveDicePoker_InvalidRerollDoesNotLockHandAndCommaSeparatedSlotsWork() {
        var exec = CreateExecutionService(out var broadcasts);
        var context = new GameSessionContext();

        context.CurrentEvent = new ChatGameEvent { Sender = "Alice", Message = "!bet 10k" };
        exec.Execute(new GameActionConfig { ActionType = "PlaceBet", Parameters = new Dictionary<string, string> { { "RequireTarget", "false" } } }, context);
        exec.Execute(new GameActionConfig { ActionType = "ResolveDicePoker", Parameters = new Dictionary<string, string> { { "Mode", "InitRound" }, { "HandSize", "5" } } }, context);

        var rollAction = new GameActionConfig { ActionType = "ResolveDicePoker", Parameters = new Dictionary<string, string> { { "Mode", "RollDice" }, { "DiceSides", "6" }, { "HandSize", "5" } } };
        foreach (int r in new[] { 1, 2, 3, 5, 6 }) {
            context.CurrentEvent = new DiceRollGameEvent { Sender = "Alice", Roll = r, MaxRoll = 6 };
            exec.Execute(rollAction, context);
        }

        var rerollAction = new GameActionConfig { ActionType = "ResolveDicePoker", Parameters = new Dictionary<string, string> { { "Mode", "RequestReroll" }, { "HandSize", "5" } } };

        // Empty, non-numeric, and out-of-range !reroll are rejected WITHOUT locking the hand
        context.CurrentEvent = new ChatGameEvent { Sender = "Alice", Message = "!reroll" };
        exec.Execute(rerollAction, context);
        context.CurrentEvent = new ChatGameEvent { Sender = "Alice", Message = "!reroll abc" };
        exec.Execute(rerollAction, context);
        context.CurrentEvent = new ChatGameEvent { Sender = "Alice", Message = "!reroll 1 7" };
        exec.Execute(rerollAction, context);
        Assert.Equal(false, context.Variables["poker_all_ready"]);
        Assert.Contains("Invalid slot '7'", broadcasts.Last());

        // Comma-separated valid slots work afterwards because hand was NOT locked
        context.CurrentEvent = new ChatGameEvent { Sender = "Alice", Message = "!reroll 1,2" };
        exec.Execute(rerollAction, context);
        Assert.Contains("rerolling slot(s) [1, 2]", broadcasts.Last());
    }
}