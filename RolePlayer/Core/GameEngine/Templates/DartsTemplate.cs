namespace RolePlayer.Core.GameEngine.Templates;

using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using System;
using System.Collections.Generic;

public class DartsTemplate : IDefaultGameTemplate {
    public string FileName => "Darts.json";

    public GameDefinition Build() {
        return new GameDefinition {
            Name = "Darts (X01)",
            Author = "Almeris",
            Description = "Official X01 darts (501/301) for 1 to N players: aim with !aim <target> (or use auto-aim), roll /random 100 per dart (3 darts/turn), reach 0 without busting. Supports Straight Out, Double Out, multi-leg matches, and optional tournament buy-in.",
            HelpText = "[Darts] Start at {Var.starting_score} and reach 0 (3 darts/turn, going below 0 = BUST & resets turn score). Join with !play. On your turn, roll /random 100 (auto-aim) or aim first: !aim T20 (or '20 triple'), D16 ('16 double'), S13 (or 13), 25 (outer bull), 50/BULL, AUTO. Check scores: !scores.",
            LocalizedHelpTexts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                ["en"] = "[Darts] Start at {Var.starting_score} and reach 0 (3 darts/turn; going below 0 = BUST & resets turn score). Join: !play. On your turn: roll /random 100 (auto-aim) or !aim <target> (e.g. T20 / '20 triple', D16 / '16 double', S13 or 13, 25, 50/BULL, AUTO). Scores: !scores.",
                ["fr"] = "[Darts] Partez de {Var.starting_score} pour atteindre 0 (3 fléchettes/tour ; dépasser 0 = BUST et retour au score du début de volée). Inscription : !play. À votre tour : /random 100 (visée auto) ou !aim <cible> (ex. T20 / '20 triple', D16 / '16 double', S13 ou 13, 25, 50/BULL, AUTO). Scores : !scores.",
                ["de"] = "[Darts] Starte bei {Var.starting_score} und erreiche genau 0 (3 Darts/Zug; unter 0 = BUST & Punktestand zurückgesetzt). Beitreten: !play. Am Zug: /random 100 (Auto-Ziel) oder !aim <Ziel> (z.B. T20 / '20 triple', D16 / '16 double', S13 oder 13, 25, 50/BULL, AUTO). Stand: !scores.",
                ["ja"] = "[Darts] {Var.starting_score} から0を目指します (1ターン3本、0未満はバーストでターン開始時の点数に戻ります)。参加: !play。自分の番: /random 100 (自動狙い) または !aim <狙い> (例: T20 / '20 triple', D16 / '16 double', S13 または 13, 25, 50/BULL, AUTO)。順位: !scores。"
            },
            DefaultAlias = "darts",
            AllowChatRegistration = true,
            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                { "TrackScores", "true" },
                { "TrackBets", "true" }
            },
            InitialVariables = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase) {
                { "starting_score", 501 },
                { "double_out", false },
                { "legs_to_win", 1 },
                { "entry_fee", 0L },
                { "commission_percent", 10 },
                { "darts_winner", "" },
                { "darts_current_player", "" },
                { "darts_match_finished", false }
            },
            ExposedVariables = new List<GameVariableDefinition> {
                new GameVariableDefinition { Key = "starting_score", Label = "Starting Score (e.g. 501 / 301)", Type = "Number" },
                new GameVariableDefinition { Key = "double_out", Label = "Double Out (Purist Official Rule)", Type = "Boolean" },
                new GameVariableDefinition { Key = "legs_to_win", Label = "Legs to Win", Type = "Number" },
                new GameVariableDefinition { Key = "entry_fee", Label = "Tournament Buy-In (Gil, 0 = Free)", Type = "Number" },
                new GameVariableDefinition { Key = "commission_percent", Label = "Organizer Commission (%)", Type = "Number" }
            },
            Stages = new List<GameStage> {
                new GameStage {
                    Id = "registration",
                    Name = "Registration",
                    GmDescription = "Players register with !play (or host adds participants). Supports 1 player (solo) or unlimited multiplayer. Advance to start!",
                    OnEnterActions = new List<GameActionConfig> {
                        new GameActionConfig { ActionType = "ClearParticipants" },
                        new GameActionConfig {
                            ActionType = "ClearBets",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                { "Scope", "All" },
                                { "ClearLastPayouts", "true" }
                            }
                        },
                        new GameActionConfig {
                            ActionType = "ResolveDarts",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                { "Mode", "InitMatch" },
                                { "ResultPrefix", "[Darts]" }
                            }
                        }
                    },
                    ActiveModules = new List<GameModuleConfig> {
                        new GameModuleConfig {
                            ModuleType = "ChatListener",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Command", "!play" } },
                            OnTriggerActions = new List<GameActionConfig> {
                                new GameActionConfig {
                                    ActionType = "ResolveDarts",
                                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                        { "Mode", "RegisterPlayer" },
                                        { "ResultPrefix", "[Darts]" }
                                    }
                                }
                            }
                        },
                        new GameModuleConfig {
                            ModuleType = "ChatListener",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Command", "!unplay" } },
                            OnTriggerActions = new List<GameActionConfig> {
                                new GameActionConfig {
                                    ActionType = "ResolveDarts",
                                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                        { "Mode", "UnregisterPlayer" },
                                        { "ResultPrefix", "[Darts]" }
                                    }
                                }
                            }
                        }
                    },
                    Transitions = new List<GameTransition> {
                        new GameTransition { TargetStageId = "playing", TriggerType = "Manual", ConditionExpression = "Participants.Count >= 1" }
                    }
                },
                new GameStage {
                    Id = "playing",
                    Name = "Playing (X01)",
                    GmDescription = "Active player optionally aims with !aim <target> (T20, D16, 20, 25, BULL, '13 triple'...) then rolls /random 100 (3 darts per turn).",
                    OnEnterActions = new List<GameActionConfig> {
                        new GameActionConfig {
                            ActionType = "ResolveDarts",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                { "Mode", "StartLeg" },
                                { "ResultPrefix", "[Darts]" }
                            }
                        }
                    },
                    ActiveModules = new List<GameModuleConfig> {
                        new GameModuleConfig {
                            ModuleType = "ChatListener",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Command", "!aim" } },
                            OnTriggerActions = new List<GameActionConfig> {
                                new GameActionConfig {
                                    ActionType = "ResolveDarts",
                                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                        { "Mode", "SetAim" },
                                        { "ResultPrefix", "[Darts]" }
                                    }
                                }
                            }
                        },
                        new GameModuleConfig {
                            ModuleType = "DiceListener",
                            ConditionExpressions = new List<string> { "Event.MaxRoll == 100" },
                            OnTriggerActions = new List<GameActionConfig> {
                                new GameActionConfig {
                                    ActionType = "ResolveDarts",
                                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                        { "Mode", "ThrowDart" },
                                        { "ResultPrefix", "[Darts]" }
                                    }
                                }
                            }
                        },
                        new GameModuleConfig {
                            ModuleType = "ChatListener",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Command", "!scores" } },
                            OnTriggerActions = new List<GameActionConfig> {
                                new GameActionConfig {
                                    ActionType = "ResolveDarts",
                                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                        { "Mode", "BroadcastStandings" },
                                        { "ResultPrefix", "[Darts]" }
                                    }
                                }
                            }
                        }
                    },
                    Transitions = new List<GameTransition> {
                        new GameTransition { TargetStageId = "finished", TriggerType = "Manual" }
                    }
                },
                new GameStage {
                    Id = "finished",
                    Name = "Match Results & Payout",
                    GmDescription = "Displays final standings, winner stats, and settles tournament pot (if buy-in > 0). Advance for a rematch or restart registration.",
                    OnEnterActions = new List<GameActionConfig> {
                        new GameActionConfig {
                            ActionType = "ResolveDarts",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                { "Mode", "SettleMatch" },
                                { "ResultPrefix", "[Darts]" }
                            }
                        }
                    },
                    Transitions = new List<GameTransition> {
                        new GameTransition { TargetStageId = "playing", TriggerType = "Manual", ConditionExpression = "Participants.Count >= 1" },
                        new GameTransition { TargetStageId = "registration", TriggerType = "Manual" }
                    }
                }
            }
        };
    }
}
