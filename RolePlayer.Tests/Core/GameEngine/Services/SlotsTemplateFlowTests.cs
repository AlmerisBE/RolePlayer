namespace RolePlayer.Tests.Core.GameEngine.Services;

using Dalamud.Plugin.Services;
using NSubstitute;
using RolePlayer.API.GameEvents.Services;
using RolePlayer.Core.Expressions.Services;
using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Engines;
using RolePlayer.Core.GameEngine.Models;
using RolePlayer.Core.GameEngine.Services;
using RolePlayer.Core.GameEngine.Services.Handlers;
using RolePlayer.Core.GameEngine.Templates;
using System.Collections.Generic;
using System.Linq;
using Xunit;

public class SlotsTemplateFlowTests {
    [Fact]
    public void EmoteSlotsTemplate_SupportsConsecutivePokeLeverPullsBetChangesLedgerAndCashout() {
        var diceParser = new DiceRollParser();
        Assert.True(diceParser.TryParse("Lancer d'un dé 7 ! Vous obtenez un  4 !", out int parsedRoll, out int parsedMax));
        Assert.Equal(4, parsedRoll);
        Assert.Equal(7, parsedMax);

        var amountParser = new BetAmountParser();
        var persistentState = Substitute.For<IGamePersistentStateService>();
        persistentState.TryGetValue("emote_slots_777_jackpot", out Arg.Any<string>())
            .Returns(ci => {
                ci[1] = "100000";
                return true;
            });
        persistentState.TryGetValue("emote_slots_777_house_bank", out Arg.Any<string>())
            .Returns(ci => {
                ci[1] = "0";
                return true;
            });

        var handlers = new List<IGameActionHandler> {
            new PlaceBetHandler(amountParser),
            new ClearBetsHandler(),
            new SetVariableHandler(),
            new BroadcastMessageHandler(),
            new RollHostDiceHandler(),
            new LoadPersistentVariableHandler(persistentState),
            new SavePersistentVariableHandler(persistentState),
            new ResolveSlots777Handler(amountParser, persistentState),
            new Slots777LedgerHandler(amountParser)
        };

        var execService = new GameActionExecutionService(handlers);
        var evaluator = new ConditionEvaluatorService(new ExpressionEvaluator());
        var framework = Substitute.For<IFramework>();

        var broadcasts = new List<string>();
        using var engine = new StateMachineEngine(evaluator, execService, framework);
        engine.BroadcastRequested += msg => broadcasts.Add(msg);

        var template = new EmoteSlotsTemplate().Build();
        Assert.Equal(28, template.InitialVariables["lever_emote_id"]);

        engine.Initialize(new GameSessionConfig { Game = template });
        engine.Start();

        // 0. 1-gil exploit is rejected by min_bet (5,000g)
        broadcasts.Clear();
        engine.ProcessEvent(new ChatGameEvent { Sender = "Exploiter", Message = "!bet 1" });
        Assert.Empty(engine.ActiveBets);
        Assert.Contains(broadcasts, b => b.Contains("Minimum stake"));

        // 1. Player sets 200k stake via !spin 200k
        engine.ProcessEvent(new ChatGameEvent { Sender = "Ysaline Sylv'anir", Message = "!spin 200k" });
        Assert.Equal("Ysaline Sylv'anir", engine.Variables["slots_active_player"]);

        // Old default emote (/wave = 16) does not pull the lever anymore
        broadcasts.Clear();
        engine.ProcessEvent(new EmoteGameEvent { Sender = "Ysaline Sylv'anir", EmoteId = 16 });
        Assert.DoesNotContain("/random 7", broadcasts);

        // Unrelated bystander cannot snipe the reserved lever with /poke (28)
        broadcasts.Clear();
        engine.ProcessEvent(new EmoteGameEvent { Sender = "Random Bystander", EmoteId = 28 });
        Assert.DoesNotContain("/random 7", broadcasts);

        // Spin #1: Ysaline pulls /poke (28) -> rolls [1, 5, 1] -> Pair (1.5x) = 300,000g (net +100,000g)
        engine.ProcessEvent(new EmoteGameEvent { Sender = "Ysaline Sylv'anir", EmoteId = 28 });
        Assert.Equal(3, broadcasts.Count(b => b == "/random 7"));
        broadcasts.Clear();

        engine.ProcessEvent(new DiceRollGameEvent { Sender = "Ysaline Sylv'anir", Roll = 1, MaxRoll = 7, IsLocalPlayer = true });
        engine.ProcessEvent(new DiceRollGameEvent { Sender = "Ysaline Sylv'anir", Roll = 5, MaxRoll = 7, IsLocalPlayer = true });
        engine.ProcessEvent(new DiceRollGameEvent { Sender = "Ysaline Sylv'anir", Roll = 1, MaxRoll = 7, IsLocalPlayer = true });

        Assert.Single(broadcasts);
        Assert.Contains("300,000g", broadcasts[0]);
        Assert.Contains("+100,000g (Bank pays)", broadcasts[0]);

        // 2. Spin #2: Ysaline pulls /poke AGAIN without typing any chat command -> keeps 200k stake, loses [1, 2, 3] -> net -200k -> cumulative -100,000g!
        broadcasts.Clear();
        engine.ProcessEvent(new EmoteGameEvent { Sender = "Ysaline Sylv'anir", EmoteId = 28 });
        Assert.Equal(3, broadcasts.Count(b => b == "/random 7"));
        broadcasts.Clear();

        engine.ProcessEvent(new DiceRollGameEvent { Sender = "Ysaline Sylv'anir", Roll = 1, MaxRoll = 7, IsLocalPlayer = true });
        engine.ProcessEvent(new DiceRollGameEvent { Sender = "Ysaline Sylv'anir", Roll = 2, MaxRoll = 7, IsLocalPlayer = true });
        engine.ProcessEvent(new DiceRollGameEvent { Sender = "Ysaline Sylv'anir", Roll = 3, MaxRoll = 7, IsLocalPlayer = true });

        Assert.Single(broadcasts);
        Assert.Contains("-200,000g", broadcasts[0]);
        Assert.Contains("-100,000g (Owes Bank)", broadcasts[0]);

        // 3. Spin #3: Ysaline changes stake via !bet 50k, then pulls /poke -> Pair (1.5x) = 75,000g (net +25,000g -> cumulative -75,000g)
        broadcasts.Clear();
        engine.ProcessEvent(new ChatGameEvent { Sender = "Ysaline Sylv'anir", Message = "!bet 50k" });
        Assert.Contains(broadcasts, b => b.Contains("50,000g"));
        broadcasts.Clear();

        engine.ProcessEvent(new EmoteGameEvent { Sender = "Ysaline Sylv'anir", EmoteId = 28 });
        Assert.Equal(3, broadcasts.Count(b => b == "/random 7"));
        broadcasts.Clear();

        engine.ProcessEvent(new DiceRollGameEvent { Sender = "Ysaline Sylv'anir", Roll = 2, MaxRoll = 7, IsLocalPlayer = true });
        engine.ProcessEvent(new DiceRollGameEvent { Sender = "Ysaline Sylv'anir", Roll = 2, MaxRoll = 7, IsLocalPlayer = true });
        engine.ProcessEvent(new DiceRollGameEvent { Sender = "Ysaline Sylv'anir", Roll = 4, MaxRoll = 7, IsLocalPlayer = true });

        Assert.Single(broadcasts);
        Assert.Contains("75,000g", broadcasts[0]);
        Assert.Contains("-75,000g (Owes Bank)", broadcasts[0]);

        // 4. Spin #4: Another player walks up and pulls /poke directly without typing !bet -> uses 10,000g default_stake, loses -> -10,000g
        broadcasts.Clear();
        engine.ProcessEvent(new EmoteGameEvent { Sender = "Guest Player", EmoteId = 28 });
        Assert.Equal(3, broadcasts.Count(b => b == "/random 7"));
        broadcasts.Clear();

        engine.ProcessEvent(new DiceRollGameEvent { Sender = "Ysaline Sylv'anir", Roll = 6, MaxRoll = 7, IsLocalPlayer = true });
        engine.ProcessEvent(new DiceRollGameEvent { Sender = "Ysaline Sylv'anir", Roll = 3, MaxRoll = 7, IsLocalPlayer = true });
        engine.ProcessEvent(new DiceRollGameEvent { Sender = "Ysaline Sylv'anir", Roll = 1, MaxRoll = 7, IsLocalPlayer = true });

        Assert.Single(broadcasts);
        Assert.Contains("Guest Player", broadcasts[0]);
        Assert.Contains("-10,000g (Owes Bank)", broadcasts[0]);

        // 5. Check !balance -> Ysaline -75k (Owes Bank), Guest Player -10k (Owes Bank), Bank +85k
        broadcasts.Clear();
        engine.ProcessEvent(new ChatGameEvent { Sender = "Ysaline Sylv'anir", Message = "!balance" });
        Assert.Single(broadcasts);
        Assert.Contains("Ysaline Sylv'anir: -75,000g (Owes Bank)", broadcasts[0]);
        Assert.Contains("Guest Player: -10,000g (Owes Bank)", broadcasts[0]);
        Assert.Contains("Bank: +85,000g", broadcasts[0]);

        // 6. Cashout Guest Player -> Guest Player owes 10,000g to Bank and resets to 0g
        broadcasts.Clear();
        engine.ProcessEvent(new ChatGameEvent { Sender = "Guest Player", Message = "!cashout" });
        Assert.Single(broadcasts);
        Assert.Contains("Cashout Guest Player: Player owes 10,000g to Bank (balance reset to 0g).", broadcasts[0]);

        var ledger = Assert.IsType<Dictionary<string, long>>(engine.Variables["__slots_player_ledger"]);
        Assert.Equal(0L, ledger["Guest Player"]);
        Assert.Equal(-75_000L, ledger["Ysaline Sylv'anir"]);
    }
}