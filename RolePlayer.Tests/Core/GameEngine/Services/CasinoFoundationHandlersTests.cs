namespace RolePlayer.Tests.Core.GameEngine.Services;

using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using NSubstitute;
using RolePlayer.API.Interop.Contracts;
using RolePlayer.Core.Expressions.Services;
using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using RolePlayer.Core.GameEngine.Services;
using RolePlayer.Core.GameEngine.Services.Handlers;
using RolePlayer.Core.Logging.Contracts;
using System;
using System.Collections.Generic;
using System.IO;
using Xunit;

public class CasinoFoundationHandlersTests {
    private GameActionExecutionService CreateExecutionService(
        out List<string> broadcasts,
        IGamePersistentStateService? persistentState = null) {

        var amountParser = new BetAmountParser();
        var stateService = persistentState ?? Substitute.For<IGamePersistentStateService>();

        var handlers = new List<IGameActionHandler> {
            new PlaceBetHandler(amountParser),
            new ClearBetsHandler(),
            new RollHostDiceHandler(),
            new BroadcastPayoutsHandler(amountParser),
            new LoadPersistentVariableHandler(stateService),
            new SavePersistentVariableHandler(stateService)
        };

        var exec = new GameActionExecutionService(handlers);
        var captured = new List<string>();
        exec.BroadcastRequested += msg => captured.Add(msg);
        broadcasts = captured;
        return exec;
    }

    [Fact]
    public void PlaceBetAndClearBets_SupportStandardReversedAndDefaultTargetBets() {
        var exec = this.CreateExecutionService(out var broadcasts);
        var context = new GameSessionContext();
        context.Variables["default_bet"] = 10_000L;

        var betAction = new GameActionConfig {
            ActionType = "PlaceBet",
            Parameters = new Dictionary<string, string> {
                { "RequireTarget", "true" },
                { "DefaultAmount", "{Var.default_bet}" },
                { "ConfirmMessage", "[Bet] {Event.Sender}: {Bet.Amount}g -> {Bet.Target}" }
            }
        };

        // 1. Standard order: !bet 50k rouge
        context.CurrentEvent = new ChatGameEvent { Sender = "Ysaline", Message = "!bet 50k rouge" };
        exec.Execute(betAction, context);

        // 2. Reversed order on numeric target: !bet 17 25k
        context.CurrentEvent = new ChatGameEvent { Sender = "Ysaline", Message = "!bet 17 25k" };
        exec.Execute(betAction, context);

        // 3. Single-argument numeric target using table default bet: !bet 17
        context.CurrentEvent = new ChatGameEvent { Sender = "Dou King", Message = "!bet 17" };
        exec.Execute(betAction, context);

        Assert.Equal(3, context.ActiveBets.Count);
        Assert.Equal(85_000L, context.TotalPoolAmount);
        Assert.Contains("Ysaline", context.Participants);
        Assert.Contains("Dou King", context.Participants);
        Assert.Equal("[Bet] Ysaline: 50,000g -> rouge", broadcasts[0]);
        Assert.Equal("[Bet] Ysaline: 25,000g -> 17", broadcasts[1]);
        Assert.Equal("[Bet] Dou King: 10,000g -> 17", broadcasts[2]);

        // Clear only Ysaline's bets via !clearbet
        context.CurrentEvent = new ChatGameEvent { Sender = "Ysaline", Message = "!clearbet" };
        exec.Execute(new GameActionConfig {
            ActionType = "ClearBets",
            Parameters = new Dictionary<string, string> { { "Scope", "CurrentSender" } }
        }, context);

        Assert.Single(context.ActiveBets);
        Assert.Equal("Dou King", context.ActiveBets[0].PlayerName);
    }

    [Fact]
    public void RollHostDiceAndBroadcastPayouts_EmitNativeRandomCommandsAndFormattedPayoutSummary() {
        var exec = this.CreateExecutionService(out var broadcasts);
        var context = new GameSessionContext();

        exec.Execute(new GameActionConfig {
            ActionType = "RollHostDice",
            Parameters = new Dictionary<string, string> { { "MaxRoll", "7" }, { "Count", "3" } }
        }, context);

        Assert.Equal(new[] { "/random 7", "/random 7", "/random 7" }, broadcasts);
        broadcasts.Clear();

        context.LastRoundPayouts.Add(new PayoutRecord { PlayerName = "Ysaline", StakeAmount = 50_000, TotalPayout = 100_000 });
        context.LastRoundPayouts.Add(new PayoutRecord { PlayerName = "Ysaline", StakeAmount = 10_000, TotalPayout = 360_000 });

        exec.Execute(new GameActionConfig { ActionType = "BroadcastPayouts" }, context);

        Assert.Single(broadcasts);
        Assert.Equal("[Payouts] Ysaline: 460,000g (+400,000g)", broadcasts[0]);
    }

    [Fact]
    public void RollHostDice_SelectsDiceForSupportedChannelsAndRandomOtherwise() {
        var exec = this.CreateExecutionService(out var broadcasts);
        var rollAction = new GameActionConfig {
            ActionType = "RollHostDice",
            Parameters = new Dictionary<string, string> { { "MaxRoll", "4" }, { "Count", "1" } }
        };

        exec.Execute(rollAction, new GameSessionContext { BroadcastChannel = GameChatChannel.Party });
        exec.Execute(rollAction, new GameSessionContext { BroadcastChannel = GameChatChannel.Alliance });
        exec.Execute(rollAction, new GameSessionContext { BroadcastChannel = GameChatChannel.FreeCompany });
        exec.Execute(rollAction, new GameSessionContext { BroadcastChannel = GameChatChannel.Say });
        exec.Execute(rollAction, new GameSessionContext { BroadcastChannel = GameChatChannel.Yell });
        exec.Execute(rollAction, new GameSessionContext { BroadcastChannel = GameChatChannel.Shout });

        exec.Execute(new GameActionConfig {
            ActionType = "RollHostDice",
            Parameters = new Dictionary<string, string> { { "MaxRoll", "4" }, { "Count", "1" }, { "Command", "/dice freecompany" } }
        }, new GameSessionContext { BroadcastChannel = GameChatChannel.Say });

        Assert.Equal(
            new[] {
                "/dice party 4",
                "/dice alliance 4",
                "/dice freecompany 4",
                "/random 4",
                "/random 4",
                "/random 4",
                "/dice freecompany 4"
            },
            broadcasts);
    }

    [Fact]
    public void PersistentStateAndCompoundConditions_PersistJackpotAndEvaluateHostAndChatTokens() {
        string tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
        Directory.CreateDirectory(tempDir);

        try {
            var pluginInterface = Substitute.For<IDalamudPluginInterface>();
            pluginInterface.ConfigDirectory.Returns(new DirectoryInfo(tempDir));
            var logger = Substitute.For<ILoggerService>();

            var stateServiceA = new GamePersistentStateService(pluginInterface, logger);
            var execA = this.CreateExecutionService(out _, stateServiceA);
            var context = new GameSessionContext();
            context.Variables["jackpot"] = 750_000L;

            execA.Execute(new GameActionConfig {
                ActionType = "SavePersistentVariable",
                Parameters = new Dictionary<string, string> { { "Key", "slots_777_jackpot" }, { "SourceVar", "jackpot" } }
            }, context);

            // Simulate plugin reload with a fresh service instance reading from disk
            var stateServiceB = new GamePersistentStateService(pluginInterface, logger);
            var execB = this.CreateExecutionService(out _, stateServiceB);
            var freshContext = new GameSessionContext();

            execB.Execute(new GameActionConfig {
                ActionType = "LoadPersistentVariable",
                Parameters = new Dictionary<string, string> { { "Key", "slots_777_jackpot" }, { "TargetVar", "loaded_jackpot" }, { "DefaultValue", "100000" } }
            }, freshContext);

            Assert.Equal(750_000L, freshContext.Variables["loaded_jackpot"]);

            // Verify compound && / || expressions with Event.IsHost and Bets.Count
            var conditionService = new ConditionEvaluatorService(new ExpressionEvaluator());
            freshContext.ActiveBets.Add(new PlayerBet { PlayerName = "Ysaline", Amount = 50_000, TargetOption = "red" });
            freshContext.CurrentEvent = new DiceRollGameEvent { Sender = "Dealer", Roll = 18, MaxRoll = 37, IsLocalPlayer = true };

            Assert.True(conditionService.Evaluate("Event.IsHost == true && Event.MaxRoll == 37 && Bets.Count >= 1", freshContext));
            Assert.False(conditionService.Evaluate("Event.IsHost == false || Event.MaxRoll == 100", freshContext));
        }
        finally {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
        }
    }

    [Fact]
    public void ChatBroadcaster_DoesNotRegisterNativeRandomArgumentsAsSystemChatMessages() {
        var nativeExec = Substitute.For<INativeExecutionService>();
        var chatGui = Substitute.For<IChatGui>();
        var logger = Substitute.For<ILoggerService>();
        var framework = Substitute.For<IFramework>();
        var tracker = new SystemMessageTracker();

        using var broadcaster = new ChatBroadcaster(nativeExec, chatGui, logger, framework, tracker);

        broadcaster.Broadcast("/random 37", GameChatChannel.Say);

        Assert.False(tracker.IsSystemMessage("37"));
        Assert.False(tracker.IsSystemMessage("/random 37"));
    }

    [Fact]
    public void PlaceBet_RejectsInvalidSyntaxExtraArgsAndInvalidTargets() {
        var exec = this.CreateExecutionService(out var broadcasts);
        var context = new GameSessionContext();

        // 1. Targetless bet (e.g. Blackjack/Slots) rejects unexpected 2nd argument and extra tokens
        var targetlessBet = new GameActionConfig {
            ActionType = "PlaceBet",
            Parameters = new Dictionary<string, string> {
                { "RequireTarget", "false" },
                { "InvalidSyntaxMessage", "SYNTAX_ERR" }
            }
        };

        context.CurrentEvent = new ChatGameEvent { Sender = "Alice", Message = "!bet 10k rouge" };
        exec.Execute(targetlessBet, context);
        context.CurrentEvent = new ChatGameEvent { Sender = "Alice", Message = "!bet 10 000" };
        exec.Execute(targetlessBet, context);
        context.CurrentEvent = new ChatGameEvent { Sender = "Alice", Message = "!bet" };
        exec.Execute(targetlessBet, context);
        Assert.Empty(context.ActiveBets);
        Assert.Equal(3, broadcasts.Count);
        Assert.All(broadcasts, m => Assert.Equal("SYNTAX_ERR", m));

        // 2. Roulette TargetValidator rejects unknown targets, extra args, and missing target (no phantom 100g default)
        broadcasts.Clear();
        var rouletteBet = new GameActionConfig {
            ActionType = "PlaceBet",
            Parameters = new Dictionary<string, string> {
                { "RequireTarget", "true" },
                { "TargetValidator", "Roulette" },
                { "InvalidSyntaxMessage", "SYNTAX_ERR" },
                { "InvalidTargetMessage", "TARGET_ERR" }
            }
        };

        context.CurrentEvent = new ChatGameEvent { Sender = "Bob", Message = "!bet 10k banane" };
        exec.Execute(rouletteBet, context);
        context.CurrentEvent = new ChatGameEvent { Sender = "Bob", Message = "!bet 10k 99" };
        exec.Execute(rouletteBet, context);
        context.CurrentEvent = new ChatGameEvent { Sender = "Bob", Message = "!bet 10k red extra" };
        exec.Execute(rouletteBet, context);
        context.CurrentEvent = new ChatGameEvent { Sender = "Bob", Message = "!bet 10 000 rouge" };
        exec.Execute(rouletteBet, context);
        context.CurrentEvent = new ChatGameEvent { Sender = "Bob", Message = "!bet 10k" };
        exec.Execute(rouletteBet, context);
        Assert.Empty(context.ActiveBets);
        Assert.Equal("TARGET_ERR", broadcasts[0]);
        Assert.Equal("TARGET_ERR", broadcasts[1]);
        Assert.Equal("SYNTAX_ERR", broadcasts[2]);
        Assert.Equal("SYNTAX_ERR", broadcasts[3]);
        Assert.Equal("SYNTAX_ERR", broadcasts[4]);

        // Valid Roulette bet succeeds
        context.CurrentEvent = new ChatGameEvent { Sender = "Bob", Message = "!bet 10k vert" };
        exec.Execute(rouletteBet, context);
        Assert.Single(context.ActiveBets);
        Assert.Equal("vert", context.ActiveBets[0].TargetOption);

        // 3. DerbyLane TargetValidator rejects out-of-range lanes and accepts 1..lane_count
        context.ActiveBets.Clear();
        context.Variables["lane_count"] = 4;
        var derbyBet = new GameActionConfig {
            ActionType = "PlaceBet",
            Parameters = new Dictionary<string, string> {
                { "RequireTarget", "true" },
                { "TargetValidator", "DerbyLane" },
                { "InvalidTargetMessage", "LANE_ERR" }
            }
        };

        context.CurrentEvent = new ChatGameEvent { Sender = "Claire", Message = "!bet 10k 9" };
        exec.Execute(derbyBet, context);
        context.CurrentEvent = new ChatGameEvent { Sender = "Claire", Message = "!bet 10k 0" };
        exec.Execute(derbyBet, context);
        context.CurrentEvent = new ChatGameEvent { Sender = "Claire", Message = "!bet 10k cheval" };
        exec.Execute(derbyBet, context);
        Assert.Empty(context.ActiveBets);

        context.CurrentEvent = new ChatGameEvent { Sender = "Claire", Message = "!bet 10k 3" };
        exec.Execute(derbyBet, context);
        Assert.Single(context.ActiveBets);
        Assert.Equal("3", context.ActiveBets[0].TargetOption);
    }
}