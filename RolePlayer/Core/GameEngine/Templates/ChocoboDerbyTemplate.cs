namespace RolePlayer.Core.GameEngine.Templates;

using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using System;
using System.Collections.Generic;

public class ChocoboDerbyTemplate : IDefaultGameTemplate {
    public string FileName => "ChocoboDerby.json";

    public GameDefinition Build() {
        return new GameDefinition {
            Name = "Chocobo Derby (Pari-Mutuel)",
            Author = "Almeris",
            Description = "Crowd bets on racers 1..4 via !bet <amount> <1..4>. Once the race starts, type !race for automatic /random or /dice rolls every 5s (!pause to pause) until a racer wins and splits the pari-mutuel pool.",
            AllowChatRegistration = true,
            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                { "TrackScores", "false" },
                { "TrackBets", "true" }
            },
            InitialVariables = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase) {
                { "lane_count", 4 },
                { "track_length", 10 },
                { "race_interval", 5 },
                { "derby_winner_lane", 0 },
                { "derby_winner_name", "" },
                { "derby_has_winner", false },
                { "derby_auto_running", false }
            },
            ExposedVariables = new List<GameVariableDefinition> {
                new GameVariableDefinition { Key = "lane_count", Label = "Number of Racers (2-8)", Type = "Number" },
                new GameVariableDefinition { Key = "track_length", Label = "Track Steps to Finish", Type = "Number" },
                new GameVariableDefinition { Key = "race_interval", Label = "Auto-Race Interval (Seconds)", Type = "Number" }
            },
            Stages = new List<GameStage> {
                new GameStage {
                    Id = "betting_open",
                    Name = "Accepting Derby Bets",
                    GmDescription = "Players bet with !bet <amount> <lane>. Advance manually to Race in Progress to close bets and enable !race.",
                    OnEnterActions = new List<GameActionConfig> {
                        new GameActionConfig {
                            ActionType = "ClearBets",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                { "Scope", "All" },
                                { "ClearLastPayouts", "true" }
                            }
                        },
                        new GameActionConfig {
                            ActionType = "InitChocoboDerby",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                { "LaneCount", "{Var.lane_count}" },
                                { "TrackLength", "{Var.track_length}" },
                                { "ResultPrefix", "[Chocobo Derby]" }
                            }
                        }
                    },
                    ActiveModules = new List<GameModuleConfig> {
                        new GameModuleConfig {
                            ModuleType = "ChatListener",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Command", "!bet" } },
                            OnTriggerActions = new List<GameActionConfig> {
                                new GameActionConfig {
                                    ActionType = "PlaceBet",
                                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                        { "RequireTarget", "true" },
                                        { "AllowMultipleTargets", "true" },
                                        { "ConfirmMessage", "[Chocobo Derby] {Event.Sender} wagers {Bet.Amount}g on #{Bet.Target}!" }
                                    }
                                }
                            }
                        }
                    },
                    Transitions = new List<GameTransition> {
                        new GameTransition { TargetStageId = "race_running", TriggerType = "Manual", ConditionExpression = "Bets.Count >= 1" }
                    }
                },
                new GameStage {
                    Id = "race_running",
                    Name = "Race in Progress",
                    GmDescription = "Type !race in chat to start automatic progression every 5s (!pause to pause), or roll manually / use !step <lane>.",
                    OnEnterActions = new List<GameActionConfig> {
                        new GameActionConfig {
                            ActionType = "BroadcastMessage",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                { "Message", "[Chocobo Derby] Bets are closed! Pool: {Bets.Pool}g — And they're off! Type !race to launch automatic progression (!pause to pause)." }
                            }
                        }
                    },
                    ActiveModules = new List<GameModuleConfig> {
                        CreateHostDiceModule(),
                        CreateManualStepModule(),
                        CreateStartAutoRaceModule()
                    },
                    Transitions = new List<GameTransition> {
                        new GameTransition { TargetStageId = "race_finished", TriggerType = "OnEvent", ConditionExpression = "Var.derby_has_winner == true" },
                        new GameTransition { TargetStageId = "race_auto", TriggerType = "OnEvent", ConditionExpression = "Var.derby_auto_running == true && Var.derby_has_winner == false" },
                        new GameTransition { TargetStageId = "betting_open", TriggerType = "Manual" }
                    }
                },
                new GameStage {
                    Id = "race_auto",
                    Name = "Race in Progress (Auto)",
                    GmDescription = "Automatic rolls are running every 5s (using /dice in Party, Alliance or Free Company, or /random otherwise). Type !pause in chat to pause the race.",
                    OnEnterActions = new List<GameActionConfig> {
                        new GameActionConfig {
                            ActionType = "BroadcastMessage",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                { "Message", "[Chocobo Derby] Auto-race started! Rolling every {Var.race_interval}s (!pause to pause)." }
                            }
                        },
                        new GameActionConfig {
                            ActionType = "RollHostDice",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                { "MaxRoll", "{Var.lane_count}" },
                                { "Count", "1" }
                            }
                        }
                    },
                    ActiveModules = new List<GameModuleConfig> {
                        new GameModuleConfig {
                            ModuleType = "TimerListener",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                { "DurationSeconds", "{Var.race_interval}" },
                                { "Repeat", "true" }
                            },
                            ConditionExpressions = new List<string> { "Var.derby_has_winner == false && Var.derby_auto_running == true" },
                            OnTriggerActions = new List<GameActionConfig> {
                                new GameActionConfig {
                                    ActionType = "RollHostDice",
                                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                        { "MaxRoll", "{Var.lane_count}" },
                                        { "Count", "1" }
                                    }
                                }
                            }
                        },
                        CreateHostDiceModule(),
                        CreateManualStepModule(),
                        new GameModuleConfig {
                            ModuleType = "ChatListener",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Command", "!pause" } },
                            ConditionExpressions = new List<string> { "Var.derby_has_winner == false" },
                            OnTriggerActions = new List<GameActionConfig> {
                                new GameActionConfig {
                                    ActionType = "SetVariable",
                                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                        { "TargetVar", "derby_auto_running" },
                                        { "Value", "false" }
                                    }
                                },
                                new GameActionConfig {
                                    ActionType = "BroadcastMessage",
                                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                        { "Message", "[Chocobo Derby] Race paused! Type !race to resume." }
                                    }
                                }
                            }
                        }
                    },
                    Transitions = new List<GameTransition> {
                        new GameTransition { TargetStageId = "race_finished", TriggerType = "OnEvent", ConditionExpression = "Var.derby_has_winner == true" },
                        new GameTransition { TargetStageId = "race_paused", TriggerType = "OnEvent", ConditionExpression = "Var.derby_auto_running == false" },
                        new GameTransition { TargetStageId = "betting_open", TriggerType = "Manual" }
                    }
                },
                new GameStage {
                    Id = "race_paused",
                    Name = "Race Paused",
                    GmDescription = "Race is paused. Type !race in chat to resume automatic rolls, or roll manually / use !step <lane>.",
                    ActiveModules = new List<GameModuleConfig> {
                        CreateHostDiceModule(),
                        CreateManualStepModule(),
                        CreateStartAutoRaceModule()
                    },
                    Transitions = new List<GameTransition> {
                        new GameTransition { TargetStageId = "race_finished", TriggerType = "OnEvent", ConditionExpression = "Var.derby_has_winner == true" },
                        new GameTransition { TargetStageId = "race_auto", TriggerType = "OnEvent", ConditionExpression = "Var.derby_auto_running == true && Var.derby_has_winner == false" },
                        new GameTransition { TargetStageId = "betting_open", TriggerType = "Manual" }
                    }
                },
                new GameStage {
                    Id = "race_finished",
                    Name = "Race Finished",
                    GmDescription = "A chocobo has crossed the finish line! Advance manually to open betting for the next race.",
                    Transitions = new List<GameTransition> {
                        new GameTransition { TargetStageId = "betting_open", TriggerType = "Manual" }
                    }
                }
            }
        };
    }

    private static GameModuleConfig CreateHostDiceModule() {
        return new GameModuleConfig {
            ModuleType = "DiceListener",
            ConditionExpressions = new List<string> { "Event.IsHost == true && Var.derby_has_winner == false" },
            OnTriggerActions = new List<GameActionConfig> {
                new GameActionConfig {
                    ActionType = "AdvanceChocoboDerby",
                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                        { "TrackLength", "{Var.track_length}" },
                        { "StepSize", "1" },
                        { "ResultPrefix", "[Chocobo Derby]" }
                    }
                }
            }
        };
    }

    private static GameModuleConfig CreateManualStepModule() {
        return new GameModuleConfig {
            ModuleType = "ChatListener",
            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Command", "!step" } },
            ConditionExpressions = new List<string> { "Event.Sender != '' && Var.derby_has_winner == false" },
            OnTriggerActions = new List<GameActionConfig> {
                new GameActionConfig {
                    ActionType = "AdvanceChocoboDerby",
                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                        { "TrackLength", "{Var.track_length}" },
                        { "LaneSource", "{Event.Arg1}" },
                        { "StepSize", "1" },
                        { "ResultPrefix", "[Chocobo Derby]" }
                    }
                }
            }
        };
    }

    private static GameModuleConfig CreateStartAutoRaceModule() {
        return new GameModuleConfig {
            ModuleType = "ChatListener",
            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Command", "!race" } },
            ConditionExpressions = new List<string> { "Var.derby_has_winner == false" },
            OnTriggerActions = new List<GameActionConfig> {
                new GameActionConfig {
                    ActionType = "SetVariable",
                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                        { "TargetVar", "derby_auto_running" },
                        { "Value", "true" }
                    }
                }
            }
        };
    }
}