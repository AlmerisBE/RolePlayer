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
            Description = "Players pull the slot lever repeatedly by performing emote ID 28 (/poke), can change their stake anytime via !bet <amount> or !spin <amount>, and settle cumulative balances via !balance and !cashout [player].",
            HelpText = "[Slots 777] Pull the lever with the configured emote (default /poke) or !bet <amount> to spin the 3 reels. Match symbols or triple 7s to win!",
            LocalizedHelpTexts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                ["en"] = "[Slots 777] Pull the lever with the configured emote (default /poke) or !bet <amount> to spin the 3 reels. Match symbols or triple 7s to win!",
                ["fr"] = "[Slots 777] Actionnez le levier avec l'emote configurée (par défaut /poke) ou !bet <montant> pour lancer les 3 rouleaux. Alignez les symboles ou un triple 7 pour gagner !",
                ["de"] = "[Slots 777] Ziehe den Hebel mit dem eingestellten Emote (Standard /poke) oder !bet <Betrag>, um die 3 Walzen zu drehen. Gleiche Symbole oder Dreifach-7 gewinnen!",
                ["ja"] = "[Slots 777] 指定エモート (既定 /poke) または !bet <金額> でレバーを引いて3リールを回します。絵柄や777が揃うと勝利！"
            },
            DefaultAlias = "slots",
            AllowChatRegistration = true,
            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                { "TrackScores", "false" },
                { "TrackBets", "true" }
            },
            InitialVariables = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase) {
                { "jackpot", 50000L },
                { "jackpot_contribution_percent", 5 },
                { "lever_emote_id", 28 },
                { "min_bet", 5000L },
                { "default_stake", 10000L },
                { "slots_house_bank", 0L },
                { "slots_session_house_bank", 0L },
                { "slots_active_player", "" },
                { "slots_lever_pulled", false },
                { "slots_last_reels", "" },
                { "slots_last_payout", 0L }
            },
            ExposedVariables = new List<GameVariableDefinition> {
                new GameVariableDefinition { Key = "lever_emote_id", Label = "Lever Emote ID (Default: 28 /poke)", Type = "Emote" },
                new GameVariableDefinition { Key = "min_bet", Label = "Minimum Spin Stake (Gil)", Type = "Number" },
                new GameVariableDefinition { Key = "default_stake", Label = "Default Spin Stake (Gil)", Type = "Number" },
                new GameVariableDefinition { Key = "jackpot_contribution_percent", Label = "Jackpot Contribution (% of Stake)", Type = "Number" },
                new GameVariableDefinition { Key = "slots_house_bank", Label = "Bank Total Earnings (Gil)", Type = "Number" }
            },
            Stages = new List<GameStage> {
                new GameStage {
                    Id = "init_jackpot",
                    Name = "Load Persistent Jackpot",
                    GmDescription = "Loads the saved progressive jackpot and bank ledger from disk and enters ready state.",
                    OnEnterActions = new List<GameActionConfig> {
                        new GameActionConfig {
                            ActionType = "LoadPersistentVariable",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                { "Key", "emote_slots_777_jackpot" },
                                { "TargetVar", "jackpot" },
                                { "DefaultValue", "50000" }
                            }
                        },
                        new GameActionConfig {
                            ActionType = "LoadPersistentVariable",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                { "Key", "emote_slots_777_house_bank" },
                                { "TargetVar", "slots_house_bank" },
                                { "DefaultValue", "0" }
                            }
                        },
                        new GameActionConfig {
                            ActionType = "BroadcastMessage",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                { "Message", "[Slots 777] Online! Jackpot: {Var.jackpot}g. Use /poke (or configured lever emote) to spin ({Var.default_stake}g), set your stake with !bet <amount> (min {Var.min_bet}g), or check !balance / !cashout!" }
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
                    GmDescription = "Players use /poke (default lever emote) repeatedly to spin, or !bet <amount> / !spin <amount> (!clearbet to reset). Use !balance to view cumulative session exchanges and !cashout [player] to settle.",
                    ActiveModules = new List<GameModuleConfig> {
                        BuildStakeCommandModule("!bet"),
                        BuildStakeCommandModule("!spin"),
                        new GameModuleConfig {
                            ModuleType = "ChatListener",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Command", "!clearbet" } },
                            ConditionExpressions = new List<string> { "Var.slots_lever_pulled == false" },
                            OnTriggerActions = new List<GameActionConfig> {
                                new GameActionConfig {
                                    ActionType = "ClearBets",
                                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Scope", "CurrentSender" } }
                                },
                                new GameActionConfig {
                                    ActionType = "SetVariable",
                                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                        { "TargetVar", "slots_active_player" },
                                        { "Value", "" }
                                    }
                                },
                                new GameActionConfig {
                                    ActionType = "BroadcastMessage",
                                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                        { "Audience", "PrivateToSender" },
                                        { "Message", "[Slots 777] {Event.Sender} reset their stake to default ({Var.default_stake}g)." }
                                    }
                                }
                            }
                        },
                        CreateLedgerSummaryModule(),
                        CreateCashoutModule(),
                        new GameModuleConfig {
                            ModuleType = "EmoteListener",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "EmoteId", "{Var.lever_emote_id}" } },
                            ConditionExpressions = new List<string> {
                                "Var.slots_lever_pulled == false",
                                "Var.slots_active_player == '' || Event.Sender == Var.slots_active_player"
                            },
                            OnTriggerActions = new List<GameActionConfig> {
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
                                        { "Value", "true" }
                                    }
                                },
                                new GameActionConfig {
                                    ActionType = "BroadcastMessage",
                                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                        { "Audience", "PrivateToSender" },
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
                                "Event.IsHost == true && Event.MaxRoll == 7 && Var.slots_lever_pulled == true && Var.slots_active_player != ''"
                            },
                            OnTriggerActions = new List<GameActionConfig> {
                                new GameActionConfig {
                                    ActionType = "ResolveSlots777",
                                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                        { "ReelSize", "7" },
                                        { "ReelCount", "3" },
                                        { "PlayerVar", "{Var.slots_active_player}" },
                                        { "DefaultStake", "{Var.default_stake}" },
                                        { "KeepStake", "true" },
                                        { "JackpotVar", "jackpot" },
                                        { "JackpotContributionPercent", "{Var.jackpot_contribution_percent}" },
                                        { "JackpotResetValue", "50000" },
                                        { "PersistentJackpotKey", "emote_slots_777_jackpot" },
                                        { "HouseBankVar", "slots_house_bank" },
                                        { "PersistentHouseBankKey", "emote_slots_777_house_bank" },
                                        { "ClearPlayerVar", "slots_active_player" },
                                        { "ClearLeverVar", "slots_lever_pulled" },
                                        { "TripleMultiplier", "15" },
                                        { "PairMultiplier", "1.5" },
                                        { "Audience", "PrivateToSender" },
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

    private static GameModuleConfig BuildStakeCommandModule(string command) {
        return new GameModuleConfig {
            ModuleType = "ChatListener",
            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Command", command } },
            ConditionExpressions = new List<string> { "Var.slots_lever_pulled == false" },
            OnTriggerActions = new List<GameActionConfig> {
                new GameActionConfig {
                    ActionType = "PlaceBet",
                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                        { "RequireTarget", "false" },
                        { "AllowMultipleTargets", "false" },
                        { "DefaultAmount", "{Var.default_stake}" },
                        { "MinBet", "{Var.min_bet}" },
                        { "ReplaceExisting", "true" },
                        { "Audience", "PrivateToSender" },
                        { "ConfirmMessage", "[Slots 777] {Event.Sender} stake set to {Bet.Amount}g per spin! Pull the lever emote now!" },
                        { "InvalidSyntaxMessage", "[Slots 777] Invalid stake. Use !bet <amount> (e.g. !bet 25k)." },
                        { "OutOfBoundsMessage", "[Slots 777] Minimum stake is {Var.min_bet}g." }
                    }
                },
                new GameActionConfig {
                    ActionType = "SetVariable",
                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                        { "TargetVar", "slots_active_player" },
                        { "Value", "{Event.Sender}" }
                    }
                }
            }
        };
    }

    private static GameModuleConfig CreateLedgerSummaryModule() {
        return new GameModuleConfig {
            ModuleType = "ChatListener",
            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Command", "!balance" } },
            OnTriggerActions = new List<GameActionConfig> {
                new GameActionConfig {
                    ActionType = "Slots777Ledger",
                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                        { "Mode", "Summary" },
                        { "ResultPrefix", "[Slots 777]" }
                    }
                }
            }
        };
    }

    private static GameModuleConfig CreateCashoutModule() {
        return new GameModuleConfig {
            ModuleType = "ChatListener",
            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Command", "!cashout" } },
            OnTriggerActions = new List<GameActionConfig> {
                new GameActionConfig {
                    ActionType = "Slots777Ledger",
                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                        { "Mode", "Cashout" },
                        { "ResultPrefix", "[Slots 777]" }
                    }
                }
            }
        };
    }
}