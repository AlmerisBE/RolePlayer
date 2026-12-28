namespace RolePlayer.Core.GameEngine.Templates;

using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using System;
using System.Collections.Generic;

public class CasinoBlackjackTemplate : IDefaultGameTemplate {
    public string FileName => "CasinoBlackjack.json";

    public GameDefinition Build() {
        return new GameDefinition {
            Name = "Casino Blackjack (vs Dealer)",
            Author = "Almeris",
            Description = "Players bet with !bet <amount>, then draw cards via /random 13 and use !double or !stand. Host rolls /random 13 automatically up to 17.",
            HelpText = "[Casino Blackjack] Place your bet with !bet <amount> (min {Var.min_bet}g). Once bets are locked, roll /random 13 to draw cards, or type !double / !stand. Closest to 21 wins!",
            LocalizedHelpTexts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                ["en"] = "[Casino Blackjack] Place your bet with !bet <amount> (min {Var.min_bet}g). Once bets are locked, roll /random 13 to draw cards, or type !double / !stand. Closest to 21 wins!",
                ["fr"] = "[Casino Blackjack] Misez avec !bet <montant> (min {Var.min_bet}g). Une fois les mises fermées, lancez /random 13 pour tirer vos cartes, ou tapez !double / !stand. Le plus proche de 21 gagne !",
                ["de"] = "[Casino Blackjack] Setze mit !bet <Betrag> (Min. {Var.min_bet}g). Sobald die Einsätze geschlossen sind, würfle /random 13 zum Ziehen oder tippe !double / !stand. Am nächsten an 21 gewinnt!",
                ["ja"] = "[Casino Blackjack] !bet <金額> (最低 {Var.min_bet}g) でベット。締切後、/random 13 でカードを引き、!double または !stand を入力してください。"
            },
            DefaultAlias = "bj",
            AllowChatRegistration = true,
            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                { "TrackScores", "false" },
                { "TrackBets", "true" }
            },
            InitialVariables = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase) {
                { "min_bet", 1000L },
                { "bj_dealer_total", 0 },
                { "bj_dealer_busted", false },
                { "bj_all_done", false },
                { "bj_last_player", "" },
                { "bj_last_total", 0 },
                { "bj_last_busted", false }
            },
            ExposedVariables = new List<GameVariableDefinition> {
                new GameVariableDefinition { Key = "min_bet", Label = "Minimum Bet (Gil)", Type = "Number" }
            },
            Stages = new List<GameStage> {
                new GameStage {
                    Id = "betting_phase",
                    Name = "Accepting Bets",
                    GmDescription = "Players place bets with !bet <amount> (or !clearbet). Advance manually to lock bets and start card draws.",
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
                                { "Message", "[Blackjack] Place your bets! Use !bet <amount> (min {Var.min_bet}g)." }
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
                                        { "ConfirmMessage", "[Blackjack] {Event.Sender} bets {Bet.Amount}g! Wait for the dealer to lock bets." },
                                        { "InvalidSyntaxMessage", "[Blackjack] Invalid bet syntax. Use !bet <amount> (e.g. !bet 10k)." },
                                        { "OutOfBoundsMessage", "[Blackjack] Bet must be at least {Var.min_bet}g." }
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
                                        { "Message", "[Blackjack] {Event.Sender}, your bet has been cleared." }
                                    }
                                }
                            }
                        }
                    },
                    Transitions = new List<GameTransition> {
                        new GameTransition { TargetStageId = "player_turn", TriggerType = "Manual", ConditionExpression = "Bets.Count >= 1" }
                    }
                },
                new GameStage {
                    Id = "player_turn",
                    Name = "Player Draws",
                    GmDescription = "Bets are locked. Players roll /random 13 to draw cards, or use !double / !stand. Advance manually to Dealer Turn when ready.",
                    OnEnterActions = new List<GameActionConfig> {
                        new GameActionConfig {
                            ActionType = "ResolveCasinoBlackjack",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                { "Mode", "InitRound" },
                                { "ResultPrefix", "[Blackjack]" }
                            }
                        }
                    },
                    ActiveModules = new List<GameModuleConfig> {
                        new GameModuleConfig {
                            ModuleType = "DiceListener",
                            ConditionExpressions = new List<string> { "Event.IsHost == false && Event.MaxRoll == 13" },
                            OnTriggerActions = new List<GameActionConfig> {
                                new GameActionConfig {
                                    ActionType = "ResolveCasinoBlackjack",
                                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                        { "Mode", "PlayerHit" },
                                        { "Audience", "PrivateToSender" },
                                        { "ResultPrefix", "[Blackjack]" }
                                    }
                                }
                            }
                        },
                        new GameModuleConfig {
                            ModuleType = "ChatListener",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Command", "!hit" } },
                            OnTriggerActions = new List<GameActionConfig> {
                                new GameActionConfig {
                                    ActionType = "BroadcastMessage",
                                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                        { "Audience", "PrivateToSender" },
                                        { "Message", "[Blackjack] Roll /random 13 to draw your next card!" }
                                    }
                                }
                            }
                        },
                        new GameModuleConfig {
                            ModuleType = "ChatListener",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Command", "!stand" } },
                            OnTriggerActions = new List<GameActionConfig> {
                                new GameActionConfig {
                                    ActionType = "ResolveCasinoBlackjack",
                                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                        { "Mode", "PlayerStand" },
                                        { "Audience", "PrivateToSender" },
                                        { "ResultPrefix", "[Blackjack]" }
                                    }
                                }
                            }
                        },
                        new GameModuleConfig {
                            ModuleType = "ChatListener",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Command", "!double" } },
                            OnTriggerActions = new List<GameActionConfig> {
                                new GameActionConfig {
                                    ActionType = "ResolveCasinoBlackjack",
                                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                        { "Mode", "PlayerDouble" },
                                        { "Audience", "PrivateToSender" },
                                        { "ResultPrefix", "[Blackjack]" }
                                    }
                                }
                            }
                        }
                    },
                    Transitions = new List<GameTransition> {
                        new GameTransition { TargetStageId = "dealer_turn", TriggerType = "Manual", ConditionExpression = "Bets.Count >= 1" }
                    }
                },
                new GameStage {
                    Id = "dealer_turn",
                    Name = "Dealer Turn",
                    GmDescription = "Host rolls /random 13 until dealer reaches 17+, then advances manually to settle payouts.",
                    OnEnterActions = new List<GameActionConfig> {
                        new GameActionConfig {
                            ActionType = "BroadcastMessage",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                { "Message", "[Blackjack] Player actions closed! Dealer is rolling /random 13..." }
                            }
                        },
                        new GameActionConfig {
                            ActionType = "RollHostDice",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                { "MaxRoll", "13" },
                                { "Count", "1" }
                            }
                        }
                    },
                    ActiveModules = new List<GameModuleConfig> {
                        new GameModuleConfig {
                            ModuleType = "DiceListener",
                            ConditionExpressions = new List<string> { "Event.IsHost == true && Event.MaxRoll == 13" },
                            OnTriggerActions = new List<GameActionConfig> {
                                new GameActionConfig {
                                    ActionType = "ResolveCasinoBlackjack",
                                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                        { "Mode", "DealerDraw" },
                                        { "ResultPrefix", "[Blackjack]" }
                                    }
                                }
                            }
                        }
                    },
                    Transitions = new List<GameTransition> {
                        new GameTransition { TargetStageId = "settle_round", TriggerType = "Manual" }
                    }
                },
                new GameStage {
                    Id = "settle_round",
                    Name = "Settle Payouts",
                    GmDescription = "Calculates and broadcasts final payouts against the dealer total.",
                    OnEnterActions = new List<GameActionConfig> {
                        new GameActionConfig {
                            ActionType = "ResolveCasinoBlackjack",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                { "Mode", "Settle" },
                                { "BlackjackMultiplier", "2.5" },
                                { "WinMultiplier", "2.0" },
                                { "PushMultiplier", "1.0" },
                                { "ResultPrefix", "[Blackjack]" }
                            }
                        }
                    },
                    Transitions = new List<GameTransition> {
                        new GameTransition { TargetStageId = "betting_phase", TriggerType = "Manual" }
                    }
                }
            }
        };
    }
}