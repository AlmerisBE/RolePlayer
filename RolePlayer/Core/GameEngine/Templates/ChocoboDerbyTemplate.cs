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
            Description = "Crowd bets on racers 1..4 via !bet <amount> <1..4>. Host advances racers with /random 4 (or !step <lane>) until one finishes and splits the pari-mutuel pool.",
            AllowChatRegistration = true,
            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                { "TrackScores", "false" },
                { "TrackBets", "true" }
            },
            InitialVariables = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase) {
                { "lane_count", 4 },
                { "track_length", 10 },
                { "derby_winner_lane", 0 },
                { "derby_winner_name", "" },
                { "derby_has_winner", false }
            },
            ExposedVariables = new List<GameVariableDefinition> {
                new GameVariableDefinition { Key = "lane_count", Label = "Number of Racers (2-8)", Type = "Number" },
                new GameVariableDefinition { Key = "track_length", Label = "Track Steps to Finish", Type = "Number" }
            },
            Stages = new List<GameStage> {
                new GameStage {
                    Id = "betting_open",
                    Name = "Accepting Derby Bets",
                    GmDescription = "Players bet with !bet <amount> <lane>. Advance manually to Race in Progress to start advancing racers.",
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
                    GmDescription = "Roll /random <lane_count> as host (or use !step <lane>) until a racer crosses the finish line.",
                    OnEnterActions = new List<GameActionConfig> {
                        new GameActionConfig {
                            ActionType = "BroadcastMessage",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                { "Message", "[Chocobo Derby] Bets are closed! Pool: {Bets.Pool}g — And they're off!" }
                            }
                        }
                    },
                    ActiveModules = new List<GameModuleConfig> {
                        new GameModuleConfig {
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
                        },
                        new GameModuleConfig {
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
                        }
                    },
                    Transitions = new List<GameTransition> {
                        new GameTransition { TargetStageId = "betting_open", TriggerType = "Manual" }
                    }
                }
            }
        };
    }
}