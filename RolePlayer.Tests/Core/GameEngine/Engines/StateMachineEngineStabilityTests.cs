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

public class StateMachineEngineStabilityTests {
    [Fact]
    public void Start_WithCircularAutoTransitions_StopsAtMaxDepthAndReportsErrorWithoutStackOverflow() {
        var evaluator = new ConditionEvaluatorService(new ExpressionEvaluator());
        var execService = new GameActionExecutionService(new IGameActionHandler[] { new BroadcastMessageHandler() });
        var framework = Substitute.For<IFramework>();

        using var engine = new StateMachineEngine(evaluator, execService, framework);
        var errors = new List<string>();
        engine.ErrorReported += err => errors.Add(err);

        var game = new GameDefinition {
            Name = "Infinite Loop Test",
            Stages = new List<GameStage> {
                new GameStage {
                    Id = "stage_a",
                    Name = "Stage A",
                    Transitions = new List<GameTransition> {
                        new GameTransition { TargetStageId = "stage_b", TriggerType = "Auto" }
                    }
                },
                new GameStage {
                    Id = "stage_b",
                    Name = "Stage B",
                    Transitions = new List<GameTransition> {
                        new GameTransition { TargetStageId = "stage_a", TriggerType = "Auto" }
                    }
                }
            }
        };

        engine.Initialize(new GameSessionConfig { Game = game });
        engine.Start();

        Assert.Contains("error_max_auto_transitions_exceeded", errors);
    }

    [Fact]
    public void ProcessEvent_WhenModuleActionAdvancesStage_DoesNotEvaluateNewStageOnEventTransitionsWithOldEvent() {
        var evaluator = new ConditionEvaluatorService(new ExpressionEvaluator());
        var handlers = new IGameActionHandler[] {
            new AdvanceStageHandler(),
            new BroadcastMessageHandler()
        };
        var execService = new GameActionExecutionService(handlers);
        var framework = Substitute.For<IFramework>();

        using var engine = new StateMachineEngine(evaluator, execService, framework);

        var game = new GameDefinition {
            Name = "Stage Isolation Test",
            Stages = new List<GameStage> {
                new GameStage {
                    Id = "stage_1",
                    Name = "Stage 1",
                    ActiveModules = new List<GameModuleConfig> {
                        new GameModuleConfig {
                            ModuleType = "ChatListener",
                            Parameters = new Dictionary<string, string> { { "Command", "!go" } },
                            OnTriggerActions = new List<GameActionConfig> {
                                new GameActionConfig { ActionType = "AdvanceStage" }
                            }
                        }
                    },
                    Transitions = new List<GameTransition> {
                        new GameTransition { TargetStageId = "stage_2", TriggerType = "Manual" }
                    }
                },
                new GameStage {
                    Id = "stage_2",
                    Name = "Stage 2",
                    Transitions = new List<GameTransition> {
                        new GameTransition { TargetStageId = "stage_3", TriggerType = "OnEvent" }
                    }
                },
                new GameStage {
                    Id = "stage_3",
                    Name = "Stage 3"
                }
            }
        };

        engine.Initialize(new GameSessionConfig { Game = game });
        engine.Start();

        engine.ProcessEvent(new ChatGameEvent { Sender = "Alice", Message = "!go" });

        // Must land cleanly on Stage 2 and NOT bleed the "!go" event into Stage 2's OnEvent transition to Stage 3
        Assert.Equal("Stage 2", engine.CurrentStageName);
    }
}