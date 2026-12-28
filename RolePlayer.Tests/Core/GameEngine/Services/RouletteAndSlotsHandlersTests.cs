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
            new ResolveSlots777Handler(parser, stateService),
            new Slots777LedgerHandler(parser)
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

        // Test roll 37 mapping to 0 (Green) — including zero/green/vert aliases paying 36x
        context.CurrentEvent = new ChatGameEvent { Sender = "Eve", Message = "!bet 10k 0" };
        exec.Execute(placeBet, context);
        context.CurrentEvent = new ChatGameEvent { Sender = "Frank", Message = "!bet 10k green" };
        exec.Execute(placeBet, context);
        context.CurrentEvent = new ChatGameEvent { Sender = "Grace", Message = "!bet 10k vert" };
        exec.Execute(placeBet, context);
        context.CurrentEvent = new DiceRollGameEvent { Sender = "Dealer", Roll = 37, MaxRoll = 37, IsLocalPlayer = true };
        exec.Execute(resolveAction, context);

        Assert.Equal(0, context.Variables["roulette_pocket"]);
        Assert.Equal("Green", context.Variables["roulette_color"]);
        Assert.Equal(360_000L, context.LastRoundPayouts.First(p => p.PlayerName == "Eve").TotalPayout);
        Assert.Equal(360_000L, context.LastRoundPayouts.First(p => p.PlayerName == "Frank").TotalPayout);
        Assert.Equal(360_000L, context.LastRoundPayouts.First(p => p.PlayerName == "Grace").TotalPayout);

        // Test dozen & column short aliases (1-12, c1) paying 3x on pocket 4
        context.CurrentEvent = new ChatGameEvent { Sender = "Heidi", Message = "!bet 10k 1-12" };
        exec.Execute(placeBet, context);
        context.CurrentEvent = new ChatGameEvent { Sender = "Ivan", Message = "!bet 10k c1" };
        exec.Execute(placeBet, context);
        context.CurrentEvent = new DiceRollGameEvent { Sender = "Dealer", Roll = 4, MaxRoll = 37, IsLocalPlayer = true };
        exec.Execute(resolveAction, context);

        Assert.Equal(30_000L, context.LastRoundPayouts.First(p => p.PlayerName == "Heidi").TotalPayout);
        Assert.Equal(30_000L, context.LastRoundPayouts.First(p => p.PlayerName == "Ivan").TotalPayout);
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
                { "HouseBankVar", "slots_house_bank" },
                { "PersistentHouseBankKey", "emote_slots_777_house_bank" },
                { "TripleMultiplier", "10" },
                { "PairMultiplier", "2" }
            }
        };

        var saveJackpot = new GameActionConfig {
            ActionType = "SavePersistentVariable",
            Parameters = new Dictionary<string, string> { { "Key", "emote_slots_777_jackpot" }, { "SourceVar", "jackpot" } }
        };

        // Three rolls of 7 -> 777 Jackpot (10 * 20,000 + 250,000 = 450,000g; net = +430,000g)
        context.CurrentEvent = new DiceRollGameEvent { Sender = "Dealer", Roll = 7, MaxRoll = 7, IsLocalPlayer = true };
        exec.Execute(resolveSlots, context);
        exec.Execute(resolveSlots, context);
        exec.Execute(resolveSlots, context);
        exec.Execute(saveJackpot, context);

        Assert.Single(context.LastRoundPayouts);
        Assert.Equal(450_000L, context.LastRoundPayouts[0].TotalPayout);
        Assert.Equal("JACKPOT 777", context.LastRoundPayouts[0].OutcomeLabel);
        Assert.Equal(100_000L, context.Variables["jackpot"]);
        Assert.Equal(-430_000L, context.Variables["slots_session_house_bank"]);
        Assert.Equal(-430_000L, context.Variables["slots_house_bank"]);

        var ledger = Assert.IsType<Dictionary<string, long>>(context.Variables["__slots_player_ledger"]);
        Assert.Equal(430_000L, ledger["Ysaline"]);

        persistentState.Received(1).SetValue("emote_slots_777_jackpot", "100000");
        persistentState.Received(1).SetValue("emote_slots_777_house_bank", "-430000");
        Assert.Contains("JACKPOT", broadcasts.Last());
        Assert.Contains("+430,000g (Bank pays)", broadcasts.Last());
    }

    [Fact]
    public void Slots777Ledger_TracksCumulativeWinsLossesBankExchangesAndCashouts() {
        var persistentState = Substitute.For<IGamePersistentStateService>();
        var exec = CreateExecutionService(out var broadcasts, persistentState);
        var context = new GameSessionContext();

        context.Variables["jackpot"] = 100_000L;
        context.Variables["slots_house_bank"] = 0L;
        context.Variables["slots_session_house_bank"] = 0L;

        var resolveSlots = new GameActionConfig {
            ActionType = "ResolveSlots777",
            Parameters = new Dictionary<string, string> {
                { "ReelSize", "7" },
                { "ReelCount", "3" },
                { "PlayerVar", "{Var.slots_active_player}" },
                { "JackpotVar", "jackpot" },
                { "JackpotContribution", "5000" },
                { "JackpotResetValue", "100000" },
                { "HouseBankVar", "slots_house_bank" },
                { "PersistentHouseBankKey", "emote_slots_777_house_bank" },
                { "TripleMultiplier", "10" },
                { "PairMultiplier", "2" }
            }
        };

        void RunSpin(string player, long stake, int r1, int r2, int r3) {
            context.Variables["slots_active_player"] = player;
            context.ActiveBets.Clear();
            context.ActiveBets.Add(new PlayerBet { PlayerName = player, Amount = stake, TargetOption = "spin" });
            context.CurrentEvent = new DiceRollGameEvent { Sender = "Dealer", Roll = r1, MaxRoll = 7, IsLocalPlayer = true };
            exec.Execute(resolveSlots, context);
            context.CurrentEvent = new DiceRollGameEvent { Sender = "Dealer", Roll = r2, MaxRoll = 7, IsLocalPlayer = true };
            exec.Execute(resolveSlots, context);
            context.CurrentEvent = new DiceRollGameEvent { Sender = "Dealer", Roll = r3, MaxRoll = 7, IsLocalPlayer = true };
            exec.Execute(resolveSlots, context);
        }

        // Spin 1: Alice loses 20k -> Alice -20k, Bank +20k
        RunSpin("Alice", 20_000L, 1, 2, 3);
        Assert.Contains("-20,000g (Owes Bank)", broadcasts.Last());

        // Spin 2: Alice wins Pair (2x) on 20k -> +20k net -> Alice 0g (Settled), Bank 0g
        RunSpin("Alice", 20_000L, 4, 4, 2);
        Assert.Contains("0g (Settled)", broadcasts.Last());

        // Spin 3: Alice wins Pair (2x) on 50k -> +50k net -> Alice +50k, Bank -50k
        RunSpin("Alice", 50_000L, 5, 5, 1);
        Assert.Contains("+50,000g (Bank pays)", broadcasts.Last());

        // Spin 4: Bob loses 15k -> Bob -15k, Bank -35k
        RunSpin("Bob", 15_000L, 1, 3, 6);
        Assert.Contains("-15,000g (Owes Bank)", broadcasts.Last());

        var ledger = Assert.IsType<Dictionary<string, long>>(context.Variables["__slots_player_ledger"]);
        Assert.Equal(50_000L, ledger["Alice"]);
        Assert.Equal(-15_000L, ledger["Bob"]);
        Assert.Equal(-35_000L, context.Variables["slots_session_house_bank"]);
        Assert.Equal(-35_000L, context.Variables["slots_house_bank"]);

        // !balance broadcasts cumulative ledger for all unsettled players and bank
        context.CurrentEvent = new ChatGameEvent { Sender = "Host", Message = "!balance" };
        exec.Execute(new GameActionConfig {
            ActionType = "Slots777Ledger",
            Parameters = new Dictionary<string, string> { { "Mode", "Summary" } }
        }, context);

        Assert.Contains("Alice: +50,000g (Bank pays)", broadcasts.Last());
        Assert.Contains("Bob: -15,000g (Owes Bank)", broadcasts.Last());
        Assert.Contains("Bank: -35,000g", broadcasts.Last());

        // !balance Alice targets only Alice
        context.CurrentEvent = new ChatGameEvent { Sender = "Host", Message = "!balance Alice" };
        exec.Execute(new GameActionConfig {
            ActionType = "Slots777Ledger",
            Parameters = new Dictionary<string, string> { { "Mode", "Summary" } }
        }, context);

        Assert.Contains("Balance Alice: Bank pays +50,000g.", broadcasts.Last());

        // !cashout Bob settles Bob only, keeping Alice's +50k and Bank's -35k
        context.CurrentEvent = new ChatGameEvent { Sender = "Host", Message = "!cashout Bob" };
        exec.Execute(new GameActionConfig {
            ActionType = "Slots777Ledger",
            Parameters = new Dictionary<string, string> { { "Mode", "Cashout" } }
        }, context);

        Assert.Contains("Cashout Bob: Player owes 15,000g to Bank (balance reset to 0g).", broadcasts.Last());
        Assert.Equal(0L, ledger["Bob"]);
        Assert.Equal(50_000L, ledger["Alice"]);

        // !balance now omits Bob and still shows Alice and Bank
        context.CurrentEvent = new ChatGameEvent { Sender = "Host", Message = "!balance" };
        exec.Execute(new GameActionConfig {
            ActionType = "Slots777Ledger",
            Parameters = new Dictionary<string, string> { { "Mode", "Summary" } }
        }, context);

        Assert.Contains("Alice: +50,000g (Bank pays)", broadcasts.Last());
        Assert.DoesNotContain("Bob:", broadcasts.Last());
        Assert.Contains("Bank: -35,000g", broadcasts.Last());
    }
}