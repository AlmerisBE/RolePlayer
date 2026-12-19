namespace RolePlayer.Tests.Core.GameEngine.Engines;

using Dalamud.Plugin.Services;
using NSubstitute;
using RolePlayer.Core.Expressions.Services;
using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Engines;
using RolePlayer.Core.GameEngine.Models;
using RolePlayer.Core.GameEngine.Services;
using RolePlayer.Core.GameEngine.Services.Handlers;
using System.Collections.Generic;
using Xunit;

public class StateMachineEnginePerformanceTests {
    [Fact]
    public void Snapshots_ReuseCachedArraysAcrossReadsAndAllowSafeMidEnumerationRemoval() {
        var parser = new BetAmountParser();
        var evaluator = new ConditionEvaluatorService(new ExpressionEvaluator());
        var execService = new GameActionExecutionService(new IGameActionHandler[] {
            new PlaceBetHandler(parser)
        });
        var framework = Substitute.For<IFramework>();

        using var engine = new StateMachineEngine(evaluator, execService, framework);
        var game = new GameDefinition {
            Name = "Snapshot Cache Test",
            Stages = new List<GameStage> {
                new GameStage {
                    Id = "betting",
                    Name = "Betting",
                    ActiveModules = new List<GameModuleConfig> {
                        new GameModuleConfig {
                            ModuleType = "ChatListener",
                            Parameters = new Dictionary<string, string> { { "Command", "!bet" } },
                            OnTriggerActions = new List<GameActionConfig> {
                                new GameActionConfig { ActionType = "PlaceBet" }
                            }
                        }
                    }
                }
            }
        };

        engine.Initialize(new GameSessionConfig { Game = game });
        engine.Start();

        engine.ProcessEvent(new ChatGameEvent { Sender = "Alice", Message = "!bet 10k" });
        engine.ProcessEvent(new ChatGameEvent { Sender = "Bob", Message = "!bet 20k" });

        // Consecutive UI reads without state mutation must return the exact same cached snapshot instance
        var firstParticipantsRead = engine.Participants;
        var secondParticipantsRead = engine.Participants;
        Assert.Same(firstParticipantsRead, secondParticipantsRead);

        var firstBetsRead = engine.ActiveBets;
        var secondBetsRead = engine.ActiveBets;
        Assert.Same(firstBetsRead, secondBetsRead);

        // Removing a participant while enumerating a previously acquired snapshot must NOT throw InvalidOperationException
        foreach (var participant in firstParticipantsRead) {
            if (participant == "Alice") engine.RemoveParticipant(participant);
        }

        var refreshedParticipants = engine.Participants;
        Assert.NotSame(firstParticipantsRead, refreshedParticipants);
        Assert.Single(refreshedParticipants);
        Assert.Equal("Bob", refreshedParticipants[0]);
    }

    [Fact]
    public void FormatString_ShortCircuitsPlainLiteralsAndSkipsInternalObjectVariables() {
        var execService = new GameActionExecutionService(new IGameActionHandler[0]);
        var context = new GameSessionContext();
        context.Variables["jackpot"] = 250_000L;
        context.Variables["__internal_state"] = new Dictionary<string, int> { { "a", 1 } };

        string plainLiteral = "PlayerHit";
        Assert.Same(plainLiteral, execService.FormatString(plainLiteral, context));

        string formatted = execService.FormatString("Jackpot: {Var.jackpot} ({Var.__internal_state})", context);
        Assert.Equal("Jackpot: 250000 ({Var.__internal_state})", formatted);
    }
}