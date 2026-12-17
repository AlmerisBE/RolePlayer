namespace RolePlayer.Tests.Core.GameEngine.Services;

using NSubstitute;
using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using RolePlayer.Core.GameEngine.Services;
using RolePlayer.Core.GameEngine.Services.Handlers;
using System.Collections.Generic;
using System.Linq;
using Xunit;

public class RouletteAndSlotsHandlersTests {
    private static GameActionExecutionService CreateExecutionService(
        out List<string> broadcasts,
        IGamePersistentStateService? persistentState = null) {

        var parser = new BetAmountParser();
        var stateService = persistentState ?? Substitute.For<IGamePersistentStateService>();

        var handlers = new List<IGameActionHandler> {
            new PlaceBetHandler(parser),
            new ClearBetsHandler(),
            new RollHostDiceHandler(),
            new BroadcastPayoutsHandler(parser),
            new SetVariableHandler(),
            new LoadPersistentVariableHandler(stateService),
            new SavePersistentVariableHandler(stateService),
            new ResolveRouletteHandler(parser),
            new ResolveSlots777Handler(parser)
        };

        var exec = new GameActionExecutionService(handlers);
        var captured = new List<string>();
        exec.BroadcastRequested += msg => captured.Add(msg);
        broadcasts = captured;
        return exec;
    }

    [Fact]
    public void ResolveRoulette_EvaluatesRedBlackDozensStraightAndZeroPocketAccurately() {
        var exec = CreateExecutionService(out var broadcasts);
        var context = new GameSessionContext();

        var placeBet = new GameActionConfig {
            ActionType = "PlaceBet",
            Parameters = new Dictionary<string, string> { { "RequireTarget", "true" } }
        };

        // Roll 32 is Red, Even, 19-36, 3rd12, col2
        context.CurrentEvent = new ChatGameEvent { Sender = "Alice", Message = "!bet 10k red" };
        exec.Execute(placeBet, context);

        context.CurrentEvent = new ChatGameEvent { Sender = "Bob", Message = "!bet 10k black" };
        exec.Execute(placeBet, context);

        context.CurrentEvent = new ChatGameEvent { Sender = "Claire", Message = "!bet 5k 32" };
        exec.Execute(placeBet, context);

        context.CurrentEvent = new ChatGameEvent { Sender = "Dave", Message = "!bet 10k 3rd12" };
        exec.Execute(placeBet, context);

        var resolveAction = new GameActionConfig {
            ActionType = "ResolveRoulette",
            Parameters = new Dictionary<string, string> {
                { "ZeroRollValue", "37" },
                { "EvenMoneyMultiplier", "2" },
                { "DozenColumnMultiplier", "3" },
                { "StraightMultiplier", "36" }
            }
        };

        context.CurrentEvent = new DiceRollGameEvent { Sender = "Dealer", Roll = 32, MaxRoll = 37, IsLocalPlayer = true };
        exec.Execute(resolveAction, context);

        Assert.Empty(context.ActiveBets);
        Assert.Equal(4, context.LastRoundPayouts.Count);

        var alice = context.LastRoundPayouts.First(p => p.PlayerName == "Alice");
        var bob = context.LastRoundPayouts.First(p => p.PlayerName == "Bob");
        var claire = context.LastRoundPayouts.First(p => p.PlayerName == "Claire");
        var dave = context.LastRoundPayouts.First(p => p.PlayerName == "Dave");

        Assert.Equal(20_000L, alice.TotalPayout);
        Assert.Equal(0L, bob.TotalPayout);
        Assert.Equal(180_000L, claire.TotalPayout);
        Assert.Equal(30_000L, dave.TotalPayout);
        Assert.Single(broadcasts);
        Assert.Contains("32 (Red)", broadcasts[0]);

        // Test roll 37 mapping to 0 (Green)
        context.CurrentEvent = new ChatGameEvent { Sender = "Eve", Message = "!bet 10k 0" };
        exec.Execute(placeBet, context);
        context.CurrentEvent = new DiceRollGameEvent { Sender = "Dealer", Roll = 37, MaxRoll = 37, IsLocalPlayer = true };
        exec.Execute(resolveAction, context);

        Assert.Equal(0, context.Variables["roulette_pocket"]);
        Assert.Equal("Green", context.Variables["roulette_color"]);
        Assert.Equal(360_000L, context.LastRoundPayouts.Single().TotalPayout);
    }

    [Fact]
    public void ResolveSlots777_AccumulatesThreeReelsAwardsJackpotAndPersistsResetValue() {
        var persistentState = Substitute.For<IGamePersistentStateService>();
        var exec = CreateExecutionService(out var broadcasts, persistentState);
        var context = new GameSessionContext();

        context.Variables["slots_active_player"] = "Ysaline";
        context.Variables["jackpot"] = 250_000L;
        context.Variables["contribution"] = 5_000L;
        context.ActiveBets.Add(new PlayerBet { PlayerName = "Ysaline", Amount = 20_000L, TargetOption = "spin" });

        var resolveSlots = new GameActionConfig {
            ActionType = "ResolveSlots777",
            Parameters = new Dictionary<string, string> {
                { "ReelSize", "7" },
                { "ReelCount", "3" },
                { "PlayerVar", "{Var.slots_active_player}" },
                { "JackpotVar", "jackpot" },
                { "JackpotContribution", "{Var.contribution}" },
                { "JackpotResetValue", "100000" },
                { "TripleMultiplier", "10" },
                { "PairMultiplier", "2" }
            }
        };

        var saveJackpot = new GameActionConfig {
            ActionType = "SavePersistentVariable",
            Parameters = new Dictionary<string, string> { { "Key", "emote_slots_777_jackpot" }, { "SourceVar", "jackpot" } }
        };

        // Three rolls of 7 -> 777 Jackpot (10 * 20,000 + 250,000 = 450,000g)
        context.CurrentEvent = new DiceRollGameEvent { Sender = "Dealer", Roll = 7, MaxRoll = 7, IsLocalPlayer = true };
        exec.Execute(resolveSlots, context);
        exec.Execute(resolveSlots, context);
        exec.Execute(resolveSlots, context);
        exec.Execute(saveJackpot, context);

        Assert.Single(context.LastRoundPayouts);
        Assert.Equal(450_000L, context.LastRoundPayouts[0].TotalPayout);
        Assert.Equal("JACKPOT 777", context.LastRoundPayouts[0].OutcomeLabel);
        Assert.Equal(100_000L, context.Variables["jackpot"]);
        persistentState.Received(1).SetValue("emote_slots_777_jackpot", "100000");
        Assert.Contains("JACKPOT", broadcasts.Last());
    }
}