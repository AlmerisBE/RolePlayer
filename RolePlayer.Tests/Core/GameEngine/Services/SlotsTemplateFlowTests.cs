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
    public void EmoteSlotsTemplate_AccumulatesAllThreeHostReelsBeforeResettingActivePlayerAndPersistingJackpot() {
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

        // 1. Player loads stake via !spin
        engine.ProcessEvent(new ChatGameEvent { Sender = "Ysaline Sylv'anir", Message = "!spin" });
        Assert.Equal("Ysaline Sylv'anir", engine.Variables["slots_active_player"]);

        // 2. Unrelated bystander performing emote 16 must NOT pull the loaded lever
        broadcasts.Clear();
        engine.ProcessEvent(new EmoteGameEvent { Sender = "Random Bystander", EmoteId = 16 });
        Assert.DoesNotContain("/random 7", broadcasts);

        // 3. Active player pulls lever emote 16 -> queues three /random 7 host commands
        engine.ProcessEvent(new EmoteGameEvent { Sender = "Ysaline Sylv'anir", EmoteId = 16 });
        Assert.Equal(3, broadcasts.Count(b => b == "/random 7"));
        broadcasts.Clear();

        // 4. Non-host dice roll must NOT rig the reels
        engine.ProcessEvent(new DiceRollGameEvent { Sender = "Cheater", Roll = 7, MaxRoll = 7, IsLocalPlayer = false });

        // 5. Host rolls 4, 1, 6 -> active player stays set across reels 1 and 2, then resolves on reel 3
        engine.ProcessEvent(new DiceRollGameEvent { Sender = "Ysaline Sylv'anir", Roll = 4, MaxRoll = 7, IsLocalPlayer = true });
        Assert.Equal("Ysaline Sylv'anir", engine.Variables["slots_active_player"]);
        Assert.Empty(broadcasts);

        engine.ProcessEvent(new DiceRollGameEvent { Sender = "Ysaline Sylv'anir", Roll = 1, MaxRoll = 7, IsLocalPlayer = true });
        Assert.Equal("Ysaline Sylv'anir", engine.Variables["slots_active_player"]);
        Assert.Empty(broadcasts);

        engine.ProcessEvent(new DiceRollGameEvent { Sender = "Ysaline Sylv'anir", Roll = 6, MaxRoll = 7, IsLocalPlayer = true });

        Assert.Single(broadcasts);
        Assert.Contains("[ Cactuar | Cherry | Gil Coin ]", broadcasts[0]);
        Assert.Contains("105,000g", broadcasts[0]);
        Assert.Equal(string.Empty, engine.Variables["slots_active_player"]);
        Assert.Equal(false, engine.Variables["slots_lever_pulled"]);
        persistentState.Received(1).SetValue("emote_slots_777_jackpot", "105000");
    }
}