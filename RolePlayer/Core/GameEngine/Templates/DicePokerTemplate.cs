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
            Description = "Players bet with !bet <amount>, roll five /random 6 dice, optionally reroll slots with !reroll 1 3 5 or !stand, and compete for the pot.",
            HelpText = "[Dice Poker] Enter the pot with !bet <amount> (min {Var.min_bet}g), roll /random 6 five times, then optionally !reroll <slots> (e.g. !reroll 1 3 5) or !stand. Best poker hand wins!",
            LocalizedHelpTexts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                ["en"] = "[Dice Poker] Enter the pot with !bet <amount> (min {Var.min_bet}g), roll /random 6 five times, then optionally !reroll <slots> (e.g. !reroll 1 3 5) or !stand. Best poker hand wins!",
                ["fr"] = "[Dice Poker] Entrez dans le pot avec !bet <montant> (min {Var.min_bet}g), lancez 5 fois /random 6, puis faites !reroll <positions> (ex. !reroll 1 3 5) ou !stand. La meilleure main gagne !",
                ["de"] = "[Dice Poker] Tritt mit !bet <Betrag> (Min. {Var.min_bet}g) bei, würfle 5x /random 6, dann optional !reroll <Plätze> (z.B. !reroll 1 3 5) oder !stand. Beste Hand gewinnt!",
                ["ja"] = "[Dice Poker] !bet <金額> (最低 {Var.min_bet}g) で参加し、/random 6 を5回振ります。!reroll <位置> (例: !reroll 1 3 5) または !stand で勝負！"
            },
            DefaultAlias = "poker",
            AllowChatRegistration = true,
            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                { "TrackScores", "false" },
                { "TrackBets", "true" }
            },
            InitialVariables = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase) {
                { "min_bet", 1000L },
                { "poker_all_ready", false },
                { "poker_winner", "" },
                { "poker_last_player", "" },
                { "poker_last_hand", "" }
            },
            ExposedVariables = new List<GameVariableDefinition> {
                new GameVariableDefinition { Key = "min_bet", Label = "Minimum Buy-In (Gil)", Type = "Number" }
            },
            Stages = new List<GameStage> {
                new GameStage {
                    Id = "draw_and_reroll",
                    Name = "Draw & Selective Reroll",
                    GmDescription = "Players bet with !bet <amount>, roll /random 6 five times, use !reroll <slots> or !stand, then host advances to Showdown.",
                    OnEnterActions = new List<GameActionConfig> {
                        new GameActionConfig {
                            ActionType = "ClearBets",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                { "Scope", "All" },
                                { "ClearLastPayouts", "true" }
                            }
                        },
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
                            ModuleType = "ChatListener",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Command", "!bet" } },
                            OnTriggerActions = new List<GameActionConfig> {
                                new GameActionConfig {
                                    ActionType = "PlaceBet",
                                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                        { "RequireTarget", "false" },
                                        { "ReplaceExisting", "true" },
                                        { "MinBet", "{Var.min_bet}" },
                                        { "Audience", "PrivateToSender" },
                                        { "ConfirmMessage", "[Dice Poker] {Event.Sender} puts {Bet.Amount}g in the pot! Roll /random 6 (5 dice)." },
                                        { "InvalidSyntaxMessage", "[Dice Poker] Invalid bet syntax. Use !bet <amount> (e.g. !bet 10k)." },
                                        { "OutOfBoundsMessage", "[Dice Poker] Minimum buy-in is {Var.min_bet}g." }
                                    }
                                }
                            }
                        },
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
                                { "ResultPrefix", "[Dice Poker]" }
                            }
                        }
                    },
                    Transitions = new List<GameTransition> {
                        new GameTransition { TargetStageId = "draw_and_reroll", TriggerType = "Manual" }
                    }
                }
            }
        };
    }
}