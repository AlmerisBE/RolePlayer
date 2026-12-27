namespace RolePlayer.Core.GameEngine.Templates;

using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using System;
using System.Collections.Generic;

public class EorzeanRouletteTemplate : IDefaultGameTemplate {
    public string FileName => "EorzeanRoulette.json";

    public GameDefinition Build() {
        return new GameDefinition {
            Name = "Eorzean Roulette (0-36)",
            Author = "Almeris",
            Description = "Players place bets with !bet <amount> <red|black|even|odd|1-18|19-36|1st12|2nd12|3rd12|0..36>. Host rolls /random 37 (37 = 0 Green).",
            DefaultAlias = "roulette",
            AllowChatRegistration = true,
            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                { "TrackScores", "false" },
                { "TrackBets", "true" }
            },
            InitialVariables = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase) {
                { "min_bet", 1000L },
                { "max_bet", 10000000L },
                { "roulette_pocket", 0 },
                { "roulette_color", "" },
                { "roulette_last_winners", "" }
            },
            ExposedVariables = new List<GameVariableDefinition> {
                new GameVariableDefinition { Key = "min_bet", Label = "Minimum Bet (Gil)", Type = "Number" },
                new GameVariableDefinition { Key = "max_bet", Label = "Maximum Bet (Gil)", Type = "Number" }
            },
            Stages = new List<GameStage> {
                new GameStage {
                    Id = "betting",
                    Name = "Accepting Bets",
                    GmDescription = "Players place bets via !bet <amount> <option> (or !clearbet). Advance manually when ready for /random 37.",
                    OnEnterActions = new List<GameActionConfig> {
                        new GameActionConfig {
                            ActionType = "ClearBets",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                { "Scope", "All" },
                                { "ClearLastPayouts", "true" }
                            }
                        },
                        new GameActionConfig {
                            ActionType = "BroadcastMessage",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                { "Message", "[Roulette] Place your bets! Use !bet <amount> <red|black|even|odd|1-18|19-36|1st12|2nd12|3rd12|0-36>." }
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
                                        { "MinBet", "{Var.min_bet}" },
                                        { "MaxBet", "{Var.max_bet}" },
                                        { "Audience", "PrivateToSender" },
                                        { "ConfirmMessage", "[Roulette] {Event.Sender} bets {Bet.Amount}g on {Bet.Target}." },
                                        { "InvalidSyntaxMessage", "[Roulette] Invalid bet. Use !bet <amount> <red|black|even|odd|0-36>." },
                                        { "OutOfBoundsMessage", "[Roulette] Bet must be between {Var.min_bet}g and {Var.max_bet}g." }
                                    }
                                }
                            }
                        },
                        new GameModuleConfig {
                            ModuleType = "ChatListener",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Command", "!clearbet" } },
                            OnTriggerActions = new List<GameActionConfig> {
                                new GameActionConfig {
                                    ActionType = "ClearBets",
                                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Scope", "CurrentSender" } }
                                },
                                new GameActionConfig {
                                    ActionType = "BroadcastMessage",
                                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                        { "Audience", "PrivateToSender" },
                                        { "Message", "[Roulette] {Event.Sender}, your active bets on this table have been cleared." }
                                    }
                                }
                            }
                        }
                    },
                    Transitions = new List<GameTransition> {
                        new GameTransition { TargetStageId = "spinning", TriggerType = "Manual", ConditionExpression = "Bets.Count >= 1" }
                    }
                },
                new GameStage {
                    Id = "spinning",
                    Name = "No More Bets (Spin)",
                    GmDescription = "Bets are locked. Host executes /random 37 to resolve the spin.",
                    OnEnterActions = new List<GameActionConfig> {
                        new GameActionConfig {
                            ActionType = "BroadcastMessage",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                { "Message", "[Roulette] No more bets! Total pot: {Bets.Pool}g. Spinning /random 37..." }
                            }
                        },
                        new GameActionConfig {
                            ActionType = "RollHostDice",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                { "MaxRoll", "37" },
                                { "Count", "1" }
                            }
                        }
                    },
                    ActiveModules = new List<GameModuleConfig> {
                        new GameModuleConfig {
                            ModuleType = "DiceListener",
                            ConditionExpressions = new List<string> { "Event.IsHost == true && Event.MaxRoll == 37" },
                            OnTriggerActions = new List<GameActionConfig> {
                                new GameActionConfig {
                                    ActionType = "ResolveRoulette",
                                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                        { "ZeroRollValue", "37" },
                                        { "EvenMoneyMultiplier", "2" },
                                        { "DozenColumnMultiplier", "3" },
                                        { "StraightMultiplier", "36" },
                                        { "ResultPrefix", "[Roulette]" }
                                    }
                                },
                                new GameActionConfig { ActionType = "AdvanceStage" }
                            }
                        }
                    },
                    Transitions = new List<GameTransition> {
                        new GameTransition { TargetStageId = "betting", TriggerType = "Manual" }
                    }
                }
            }
        };
    }
}