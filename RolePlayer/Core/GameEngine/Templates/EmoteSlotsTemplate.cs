namespace RolePlayer.Core.GameEngine.Templates;

using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using System;
using System.Collections.Generic;

public class EmoteSlotsTemplate : IDefaultGameTemplate {
    public string FileName => "EmoteSlots.json";

    public GameDefinition Build() {
        return new GameDefinition {
            Name = "Emote Slots 777",
            Author = "Almeris",
            Description = "Players pull the slot lever by performing emote ID 16 (/wave) after !spin [stake]. Host rolls three /random 7 pulls with a persistent progressive jackpot.",
            AllowChatRegistration = true,
            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                { "TrackScores", "false" },
                { "TrackBets", "true" }
            },
            InitialVariables = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase) {
                { "jackpot", 100000L },
                { "jackpot_contribution", 5000L },
                { "lever_emote_id", 16 },
                { "default_stake", 10000L },
                { "slots_active_player", "" },
                { "slots_lever_pulled", false },
                { "slots_last_reels", "" },
                { "slots_last_payout", 0L }
            },
            ExposedVariables = new List<GameVariableDefinition> {
                new GameVariableDefinition { Key = "lever_emote_id", Label = "Lever Emote ID (Default: 16 /wave)", Type = "Emote" },
                new GameVariableDefinition { Key = "default_stake", Label = "Default Spin Stake (Gil)", Type = "Number" },
                new GameVariableDefinition { Key = "jackpot_contribution", Label = "Jackpot Contribution Per Spin (Gil)", Type = "Number" }
            },
            Stages = new List<GameStage> {
                new GameStage {
                    Id = "init_jackpot",
                    Name = "Load Persistent Jackpot",
                    GmDescription = "Loads the saved progressive jackpot from disk and enters ready state.",
                    OnEnterActions = new List<GameActionConfig> {
                        new GameActionConfig {
                            ActionType = "LoadPersistentVariable",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                { "Key", "emote_slots_777_jackpot" },
                                { "TargetVar", "jackpot" },
                                { "DefaultValue", "100000" }
                            }
                        },
                        new GameActionConfig {
                            ActionType = "BroadcastMessage",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                { "Message", "[Slots 777] Online! Current Progressive Jackpot: {Var.jackpot}g. Type !spin [stake] then perform the lever emote!" }
                            }
                        }
                    },
                    Transitions = new List<GameTransition> {
                        new GameTransition { TargetStageId = "waiting_for_player", TriggerType = "Auto" }
                    }
                },
                new GameStage {
                    Id = "waiting_for_player",
                    Name = "Waiting For Lever Pull",
                    GmDescription = "A player types !spin [amount] and performs the lever emote. Host rolls three /random 7 pulls automatically.",
                    ActiveModules = new List<GameModuleConfig> {
                        new GameModuleConfig {
                            ModuleType = "ChatListener",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Command", "!spin" } },
                            ConditionExpressions = new List<string> { "Var.slots_lever_pulled == false" },
                            OnTriggerActions = new List<GameActionConfig> {
                                new GameActionConfig {
                                    ActionType = "ClearBets",
                                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Scope", "All" } }
                                },
                                new GameActionConfig {
                                    ActionType = "PlaceBet",
                                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                        { "RequireTarget", "false" },
                                        { "DefaultAmount", "{Var.default_stake}" },
                                        { "ReplaceExisting", "true" }
                                    }
                                },
                                new GameActionConfig {
                                    ActionType = "SetVariable",
                                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                        { "TargetVar", "slots_active_player" },
                                        { "Value", "{Event.Sender}" }
                                    }
                                },
                                new GameActionConfig {
                                    ActionType = "SetVariable",
                                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                        { "TargetVar", "slots_lever_pulled" },
                                        { "Value", "false" }
                                    }
                                },
                                new GameActionConfig {
                                    ActionType = "BroadcastMessage",
                                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                        { "Message", "[Slots 777] {Event.Sender} loaded {Bets.Pool}g! Pull the lever emote now!" }
                                    }
                                }
                            }
                        },
                        new GameModuleConfig {
                            ModuleType = "EmoteListener",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "EmoteId", "{Var.lever_emote_id}" } },
                            ConditionExpressions = new List<string> {
                                "Var.slots_active_player != '' && Var.slots_lever_pulled == false && Event.Sender == Var.slots_active_player"
                            },
                            OnTriggerActions = new List<GameActionConfig> {
                                new GameActionConfig {
                                    ActionType = "SetVariable",
                                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                        { "TargetVar", "slots_lever_pulled" },
                                        { "Value", "true" }
                                    }
                                },
                                new GameActionConfig {
                                    ActionType = "BroadcastMessage",
                                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                        { "Message", "[Slots 777] Lever pulled by {Event.Sender}! Rolling 3 reels (/random 7)..." }
                                    }
                                },
                                new GameActionConfig {
                                    ActionType = "RollHostDice",
                                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                        { "MaxRoll", "7" },
                                        { "Count", "3" }
                                    }
                                }
                            }
                        },
                        new GameModuleConfig {
                            ModuleType = "DiceListener",
                            ConditionExpressions = new List<string> {
                                "Event.IsHost == true && Event.MaxRoll == 7 && Var.slots_active_player != ''"
                            },
                            OnTriggerActions = new List<GameActionConfig> {
                                new GameActionConfig {
                                    ActionType = "ResolveSlots777",
                                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                        { "ReelSize", "7" },
                                        { "ReelCount", "3" },
                                        { "PlayerVar", "{Var.slots_active_player}" },
                                        { "DefaultStake", "{Var.default_stake}" },
                                        { "JackpotVar", "jackpot" },
                                        { "JackpotContribution", "{Var.jackpot_contribution}" },
                                        { "JackpotResetValue", "100000" },
                                        { "PersistentJackpotKey", "emote_slots_777_jackpot" },
                                        { "ClearPlayerVar", "slots_active_player" },
                                        { "ClearLeverVar", "slots_lever_pulled" },
                                        { "TripleMultiplier", "10" },
                                        { "PairMultiplier", "2" },
                                        { "ResultPrefix", "[Slots 777]" }
                                    }
                                }
                            }
                        }
                    }
                }
            }
        };
    }
}