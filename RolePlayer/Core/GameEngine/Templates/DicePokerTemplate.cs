namespace RolePlayer.Core.GameEngine.Templates;

using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using System;
using System.Collections.Generic;

public class DicePokerTemplate : IDefaultGameTemplate {
    public string FileName => "DicePoker.json";

    public GameDefinition Build() {
        return new GameDefinition {
            Name = "Five-Dice Poker Draw",
            Author = "Almeris",
            Description = "Players enter with a fixed buy-in (!bet), roll five /random 6 dice, optionally reroll slots with !reroll 1 3 5 or !stand, and compete for the pot (minus optional house commission).",
            HelpText = "[Dice Poker] Enter the pot with !bet (fixed buy-in: {Var.buy_in}g), roll /random 6 five times once bets are locked, then !reroll <slots> (e.g. !reroll 1 3 5) or !stand. Best poker hand wins!",
            LocalizedHelpTexts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                ["en"] = "[Dice Poker] Enter the pot with !bet (fixed buy-in: {Var.buy_in}g), roll /random 6 five times once bets are locked, then !reroll <slots> (e.g. !reroll 1 3 5) or !stand. Best poker hand wins!",
                ["fr"] = "[Dice Poker] Entrez dans le pot avec !bet (mise fixe : {Var.buy_in}g), lancez 5 fois /random 6 une fois les mises fermées, puis !reroll <positions> (ex. !reroll 1 3 5) ou !stand. La meilleure main gagne !",
                ["de"] = "[Dice Poker] Tritt mit !bet (fester Einsatz: {Var.buy_in}g) bei, würfle nach Annahmeschluss 5x /random 6, dann !reroll <Plätze> (z.B. !reroll 1 3 5) oder !stand. Beste Hand gewinnt!",
                ["ja"] = "[Dice Poker] !bet (固定参加費: {Var.buy_in}g) で参加し、締切後に /random 6 を5回振ります。!reroll <位置> (例: !reroll 1 3 5) または !stand で勝負！"
            },
            DefaultAlias = "poker",
            AllowChatRegistration = true,
            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                { "TrackScores", "false" },
                { "TrackBets", "true" }
            },
            InitialVariables = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase) {
                { "buy_in", 10000L },
                { "house_rake_percent", 10 },
                { "poker_all_ready", false },
                { "poker_winner", "" },
                { "poker_last_player", "" },
                { "poker_last_hand", "" }
            },
            ExposedVariables = new List<GameVariableDefinition> {
                new GameVariableDefinition { Key = "buy_in", Label = "Fixed Buy-In (Gil)", Type = "Number" },
                new GameVariableDefinition { Key = "house_rake_percent", Label = "Bank Commission (%)", Type = "Number" }
            },
            Stages = new List<GameStage> {
                new GameStage {
                    Id = "betting",
                    Name = "Accepting Buy-Ins",
                    GmDescription = "Players enter the pot with !bet (fixed buy-in) or !clearbet. Advance manually to lock the pot and begin rolling.",
                    OnEnterActions = new List<GameActionConfig> {
                        new GameActionConfig {
                            ActionType = "ClearBets",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                { "Scope", "All" },
                                { "ClearLastPayouts", "false" }
                            }
                        },
                        new GameActionConfig {
                            ActionType = "BroadcastMessage",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                { "Message", "[Dice Poker] Pot open! Type !bet to enter ({Var.buy_in}g fixed buy-in)." }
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
                                        { "RequireTarget", "false" },
                                        { "ReplaceExisting", "true" },
                                        { "DefaultAmount", "{Var.buy_in}" },
                                        { "MinBet", "{Var.buy_in}" },
                                        { "MaxBet", "{Var.buy_in}" },
                                        { "Audience", "PrivateToSender" },
                                        { "ConfirmMessage", "[Dice Poker] {Event.Sender} puts {Bet.Amount}g in the pot! Wait for bets to close." },
                                        { "InvalidSyntaxMessage", "[Dice Poker] Use !bet (fixed buy-in: {Var.buy_in}g)." },
                                        { "OutOfBoundsMessage", "[Dice Poker] Buy-in is fixed at exactly {Var.buy_in}g (use !bet)." }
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
                                        { "Message", "[Dice Poker] {Event.Sender}, your buy-in has been cleared." }
                                    }
                                }
                            }
                        }
                    },
                    Transitions = new List<GameTransition> {
                        new GameTransition { TargetStageId = "draw_and_reroll", TriggerType = "Manual", ConditionExpression = "Bets.Count >= 1" }
                    }
                },
                new GameStage {
                    Id = "draw_and_reroll",
                    Name = "Draw & Selective Reroll",
                    GmDescription = "Pot is locked. Players roll /random 6 five times, use !reroll <slots> or !stand, then host advances to Showdown.",
                    OnEnterActions = new List<GameActionConfig> {
                        new GameActionConfig {
                            ActionType = "ResolveDicePoker",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                { "Mode", "InitRound" },
                                { "DiceSides", "6" },
                                { "HandSize", "5" },
                                { "ResultPrefix", "[Dice Poker]" }
                            }
                        }
                    },
                    ActiveModules = new List<GameModuleConfig> {
                        new GameModuleConfig {
                            ModuleType = "DiceListener",
                            ConditionExpressions = new List<string> { "Event.IsHost == false && Event.MaxRoll == 6" },
                            OnTriggerActions = new List<GameActionConfig> {
                                new GameActionConfig {
                                    ActionType = "ResolveDicePoker",
                                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                        { "Mode", "RollDice" },
                                        { "DiceSides", "6" },
                                        { "HandSize", "5" },
                                        { "Audience", "PrivateToSender" },
                                        { "ResultPrefix", "[Dice Poker]" }
                                    }
                                }
                            }
                        },
                        new GameModuleConfig {
                            ModuleType = "ChatListener",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Command", "!reroll" } },
                            OnTriggerActions = new List<GameActionConfig> {
                                new GameActionConfig {
                                    ActionType = "ResolveDicePoker",
                                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                        { "Mode", "RequestReroll" },
                                        { "HandSize", "5" },
                                        { "Audience", "PrivateToSender" },
                                        { "ResultPrefix", "[Dice Poker]" }
                                    }
                                }
                            }
                        },
                        new GameModuleConfig {
                            ModuleType = "ChatListener",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Command", "!stand" } },
                            OnTriggerActions = new List<GameActionConfig> {
                                new GameActionConfig {
                                    ActionType = "ResolveDicePoker",
                                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                        { "Mode", "Stand" },
                                        { "Audience", "PrivateToSender" },
                                        { "ResultPrefix", "[Dice Poker]" }
                                    }
                                }
                            }
                        }
                    },
                    Transitions = new List<GameTransition> {
                        new GameTransition { TargetStageId = "showdown", TriggerType = "Manual", ConditionExpression = "Bets.Count >= 1" }
                    }
                },
                new GameStage {
                    Id = "showdown",
                    Name = "Showdown & Pot Payout",
                    GmDescription = "Compares final five-dice hands and awards the pot to the winning hand(s).",
                    OnEnterActions = new List<GameActionConfig> {
                        new GameActionConfig {
                            ActionType = "ResolveDicePoker",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                { "Mode", "Settle" },
                                { "HouseRakePercent", "{Var.house_rake_percent}" },
                                { "ResultPrefix", "[Dice Poker]" }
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