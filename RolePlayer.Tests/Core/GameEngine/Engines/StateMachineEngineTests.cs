namespace RolePlayer.Tests.Core.GameEngine.Engines;

using Dalamud.Plugin.Services;
using NSubstitute;
using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Engines;
using RolePlayer.Core.GameEngine.Models;
using System.Collections.Generic;
using Xunit;

public class StateMachineEngineTests {
    private StateMachineEngine CreateEngine(out IGameActionExecutionService actionService, out IFramework framework, string timerSeconds = "60") {
        var evaluator = Substitute.For<IConditionEvaluatorService>();
        evaluator.EvaluateAll(Arg.Any<IEnumerable<string>>(), Arg.Any<GameSessionContext>()).Returns(true);

        actionService = Substitute.For<IGameActionExecutionService>();
        framework = Substitute.For<IFramework>();

        var engine = new StateMachineEngine(evaluator, actionService, framework);

        var config = new GameSessionConfig {
            Game = new GameDefinition {
                Name = "Test Game",
                InitialVariables = new Dictionary<string, object> { { "test_var", 1 } },
                Stages = new List<GameStage> {
                    new GameStage {
                        Id = "stage1",
                        Name = "Registration",
                        ActiveModules = new List<GameModuleConfig> {
                            new GameModuleConfig {
                                ModuleType = "ChatListener",
                                Parameters = new Dictionary<string, string> { { "Command", "!join" } },
                                OnTriggerActions = new List<GameActionConfig> {
                                    new GameActionConfig { ActionType = "RegisterPlayer" }
                                }
                            },
                            new GameModuleConfig {
                                ModuleType = "TimerListener",
                                Parameters = new Dictionary<string, string> { { "DurationSeconds", timerSeconds } },
                                OnTriggerActions = new List<GameActionConfig> {
                                    new GameActionConfig { ActionType = "BroadcastMessage" }
                                }
                            }
                        },
                        Transitions = new List<GameTransition> {
                            new GameTransition { TargetStageId = "stage2", TriggerType = "Manual" }
                        }
                    },
                    new GameStage { Id = "stage2", Name = "Playing" }
                }
            }
        };

        engine.Initialize(config);
        return engine;
    }

    [Fact]
    public void Start_InitializesContextAndSetsFirstStage() {
        using var engine = this.CreateEngine(out _, out _);

        engine.Start();

        Assert.True(engine.IsRunning);
        Assert.Equal("Registration", engine.CurrentStageName);
    }

    [Fact]
    public void ProcessEvent_WithMatchingModule_ExecutesActions() {
        using var engine = this.CreateEngine(out var actionService, out _);
        engine.Start();
        actionService.ClearReceivedCalls();

        var chatEvent = new ChatGameEvent { Sender = "Player1", Message = "!join" };
        engine.ProcessEvent(chatEvent);

        Assert.True(engine.IsRunning);
        actionService.Received(1).ExecuteAll(Arg.Any<IEnumerable<GameActionConfig>>(), Arg.Any<GameSessionContext>());
    }

    [Fact]
    public void AdvanceStage_TransitionsToNextDefinedStage() {
        using var engine = this.CreateEngine(out _, out _);
        engine.Start();

        Assert.Equal("Registration", engine.CurrentStageName);

        engine.AdvanceStage();

        Assert.Equal("Playing", engine.CurrentStageName);
    }

    [Fact]
    public void OnFrameworkUpdate_WithTimerListener_ExecutesOnlyWhenExpired() {
        using var activeTimerEngine = this.CreateEngine(out var waitingActionService, out var waitingFramework, "60");
        activeTimerEngine.Start();
        waitingActionService.ClearReceivedCalls();

        waitingFramework.Update += Raise.Event<IFramework.OnUpdateDelegate>(waitingFramework);
        waitingActionService.DidNotReceiveWithAnyArgs().ExecuteAll(default!, default!);

        using var expiredTimerEngine = this.CreateEngine(out var expiredActionService, out var expiredFramework, "0");
        expiredTimerEngine.Start();
        expiredActionService.ClearReceivedCalls();

        expiredFramework.Update += Raise.Event<IFramework.OnUpdateDelegate>(expiredFramework);
        expiredActionService.Received(1).ExecuteAll(Arg.Any<IEnumerable<GameActionConfig>>(), Arg.Any<GameSessionContext>());
        Assert.Empty(expiredTimerEngine.RemainingTimers);
    }

    [Fact]
    public void OnFrameworkUpdate_WithRepeatingTimerListener_ReschedulesUntilStageChanges() {
        var evaluator = Substitute.For<IConditionEvaluatorService>();
        evaluator.EvaluateAll(Arg.Any<IEnumerable<string>>(), Arg.Any<GameSessionContext>()).Returns(true);

        var actionService = Substitute.For<IGameActionExecutionService>();
        var framework = Substitute.For<IFramework>();
        var nowUtc = new System.DateTime(2026, 1, 1, 12, 0, 0, System.DateTimeKind.Utc);

        using var engine = new StateMachineEngine(evaluator, actionService, framework, () => nowUtc);
        engine.Initialize(new GameSessionConfig {
            Game = new GameDefinition {
                Name = "Repeating Timer Test",
                Stages = new List<GameStage> {
                    new GameStage {
                        Id = "loop",
                        Name = "Loop",
                        ActiveModules = new List<GameModuleConfig> {
                            new GameModuleConfig {
                                ModuleType = "TimerListener",
                                Parameters = new Dictionary<string, string> {
                                    { "DurationSeconds", "5" },
                                    { "Repeat", "true" }
                                },
                                OnTriggerActions = new List<GameActionConfig> {
                                    new GameActionConfig { ActionType = "RollHostDice" }
                                }
                            }
                        },
                        Transitions = new List<GameTransition> {
                            new GameTransition { TargetStageId = "done", TriggerType = "Manual" }
                        }
                    },
                    new GameStage { Id = "done", Name = "Done" }
                }
            }
        });

        engine.Start();
        actionService.ClearReceivedCalls();

        nowUtc = nowUtc.AddSeconds(5);
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        actionService.Received(1).ExecuteAll(Arg.Any<IEnumerable<GameActionConfig>>(), Arg.Any<GameSessionContext>());
        Assert.Single(engine.RemainingTimers);

        nowUtc = nowUtc.AddSeconds(5);
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        actionService.Received(2).ExecuteAll(Arg.Any<IEnumerable<GameActionConfig>>(), Arg.Any<GameSessionContext>());
        Assert.Single(engine.RemainingTimers);

        engine.AdvanceStage();
        Assert.Empty(engine.RemainingTimers);
    }
}