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
    public void EmoteSlotsTemplate_SupportsConsecutiveLeverPullsBetChangesAndDirectDefaultSpins() {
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

        var handlers = new List<IGameActionHandler> {
            new PlaceBetHandler(amountParser),
            new ClearBetsHandler(),
            new SetVariableHandler(),
            new BroadcastMessageHandler(),
            new RollHostDiceHandler(),
            new LoadPersistentVariableHandler(persistentState),
            new SavePersistentVariableHandler(persistentState),
            new ResolveSlots777Handler(amountParser, persistentState)
        };

        var execService = new GameActionExecutionService(handlers);
        var evaluator = new ConditionEvaluatorService(new ExpressionEvaluator());
        var framework = Substitute.For<IFramework>();

        var broadcasts = new List<string>();
        using var engine = new StateMachineEngine(evaluator, execService, framework);
        engine.BroadcastRequested += msg => broadcasts.Add(msg);

        var template = new EmoteSlotsTemplate().Build();
        engine.Initialize(new GameSessionConfig { Game = template });
        engine.Start();

        // 1. Player sets 200k stake via !spin 200k
        engine.ProcessEvent(new ChatGameEvent { Sender = "Ysaline Sylv'anir", Message = "!spin 200k" });
        Assert.Equal("Ysaline Sylv'anir", engine.Variables["slots_active_player"]);

        // Unrelated bystander cannot snipe the reserved lever
        broadcasts.Clear();
        engine.ProcessEvent(new EmoteGameEvent { Sender = "Random Bystander", EmoteId = 16 });
        Assert.DoesNotContain("/random 7", broadcasts);

        // Spin #1: Ysaline pulls /wave -> rolls [1, 5, 1] -> Pair (2x) = 400,000g
        engine.ProcessEvent(new EmoteGameEvent { Sender = "Ysaline Sylv'anir", EmoteId = 16 });
        Assert.Equal(3, broadcasts.Count(b => b == "/random 7"));
        broadcasts.Clear();

        engine.ProcessEvent(new DiceRollGameEvent { Sender = "Ysaline Sylv'anir", Roll = 1, MaxRoll = 7, IsLocalPlayer = true });
        engine.ProcessEvent(new DiceRollGameEvent { Sender = "Ysaline Sylv'anir", Roll = 5, MaxRoll = 7, IsLocalPlayer = true });
        engine.ProcessEvent(new DiceRollGameEvent { Sender = "Ysaline Sylv'anir", Roll = 1, MaxRoll = 7, IsLocalPlayer = true });

        Assert.Single(broadcasts);
        Assert.Contains("400,000g", broadcasts[0]);

        // 2. Spin #2: Ysaline immediately pulls /wave AGAIN without typing any chat command -> keeps 200k stake!
        broadcasts.Clear();
        engine.ProcessEvent(new EmoteGameEvent { Sender = "Ysaline Sylv'anir", EmoteId = 16 });
        Assert.Equal(3, broadcasts.Count(b => b == "/random 7"));
        broadcasts.Clear();

        engine.ProcessEvent(new DiceRollGameEvent { Sender = "Ysaline Sylv'anir", Roll = 3, MaxRoll = 7, IsLocalPlayer = true });
        engine.ProcessEvent(new DiceRollGameEvent { Sender = "Ysaline Sylv'anir", Roll = 3, MaxRoll = 7, IsLocalPlayer = true });
        engine.ProcessEvent(new DiceRollGameEvent { Sender = "Ysaline Sylv'anir", Roll = 2, MaxRoll = 7, IsLocalPlayer = true });

        Assert.Single(broadcasts);
        Assert.Contains("400,000g", broadcasts[0]);

        // 3. Spin #3: Ysaline changes stake via !bet 50k, then pulls /wave -> Pair (2x) = 100,000g
        broadcasts.Clear();
        engine.ProcessEvent(new ChatGameEvent { Sender = "Ysaline Sylv'anir", Message = "!bet 50k" });
        Assert.Contains(broadcasts, b => b.Contains("50,000g"));
        broadcasts.Clear();

        engine.ProcessEvent(new EmoteGameEvent { Sender = "Ysaline Sylv'anir", EmoteId = 16 });
        Assert.Equal(3, broadcasts.Count(b => b == "/random 7"));
        broadcasts.Clear();

        engine.ProcessEvent(new DiceRollGameEvent { Sender = "Ysaline Sylv'anir", Roll = 2, MaxRoll = 7, IsLocalPlayer = true });
        engine.ProcessEvent(new DiceRollGameEvent { Sender = "Ysaline Sylv'anir", Roll = 2, MaxRoll = 7, IsLocalPlayer = true });
        engine.ProcessEvent(new DiceRollGameEvent { Sender = "Ysaline Sylv'anir", Roll = 4, MaxRoll = 7, IsLocalPlayer = true });

        Assert.Single(broadcasts);
        Assert.Contains("100,000g", broadcasts[0]);

        // 4. Spin #4: Another player walks up and pulls /wave directly without typing !bet -> uses 10,000g default_stake
        broadcasts.Clear();
        engine.ProcessEvent(new EmoteGameEvent { Sender = "Guest Player", EmoteId = 16 });
        Assert.Equal(3, broadcasts.Count(b => b == "/random 7"));
        broadcasts.Clear();

        engine.ProcessEvent(new DiceRollGameEvent { Sender = "Ysaline Sylv'anir", Roll = 6, MaxRoll = 7, IsLocalPlayer = true });
        engine.ProcessEvent(new DiceRollGameEvent { Sender = "Ysaline Sylv'anir", Roll = 6, MaxRoll = 7, IsLocalPlayer = true });
        engine.ProcessEvent(new DiceRollGameEvent { Sender = "Ysaline Sylv'anir", Roll = 1, MaxRoll = 7, IsLocalPlayer = true });

        Assert.Single(broadcasts);
        Assert.Contains("Guest Player", broadcasts[0]);
        Assert.Contains("20,000g", broadcasts[0]);
    }
}