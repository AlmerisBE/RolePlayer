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
            Description = "Pari-mutuel chocobo racing with organizer bank commission (default 10%, disableable) and full jackpot rollover when no one wins. Players bet with !bet <amount> <1..4>; once started, use !race for auto-rolls every 5s and !pause to pause.",
            HelpText = "[Chocobo Derby] Bet on a racer (1-4) with !bet <amount> <1-4> (min {Var.min_bet}g). Watch the race unfold — winning bettors split the pot (minus commission), or it rolls into the jackpot!",
            LocalizedHelpTexts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                ["en"] = "[Chocobo Derby] Bet on a racer (1-4) with !bet <amount> <1-4> (min {Var.min_bet}g). Watch the race unfold — winning bettors split the pot (minus commission), or it rolls into the jackpot!",
                ["fr"] = "[Chocobo Derby] Pariez sur un chocobo (1 à 4) avec !bet <montant> <1-4> (min {Var.min_bet}g). Les gagnants se partagent la cagnotte (hors commission), sinon elle rejoint le jackpot !",
                ["de"] = "[Chocobo Derby] Wette auf einen Chocobo (1-4) mit !bet <Betrag> <1-4> (Min. {Var.min_bet}g). Gewinner teilen sich den Pot (abzgl. Gebühr), sonst wandert er in den Jackpot!",
                ["ja"] = "[Chocobo Derby] !bet <金額> <1-4> (最低 {Var.min_bet}g) で1〜4番のチョコボに賭けます。的中者でプールを山分け、不在時はジャックポットに繰り越されます！"
            },
            DefaultAlias = "derby",
            AllowChatRegistration = true,
            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                { "TrackScores", "false" },
                { "TrackBets", "true" }
            },
            InitialVariables = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase) {
                { "min_bet", 1000L },
                { "lane_count", 4 },
                { "track_length", 10 },
                { "race_interval", 5 },
                { "standings_every_steps", 3 },
                { "enable_house_commission", true },
                { "house_rake_percent", 10 },
                { "derby_jackpot", 0L },
                { "derby_house_bank", 0L },
                { "derby_session_house_bank", 0L },
                { "derby_winner_lane", 0 },
                { "derby_winner_name", "" },
                { "derby_has_winner", false },
                { "derby_auto_running", false }
            },
            ExposedVariables = new List<GameVariableDefinition> {
                new GameVariableDefinition { Key = "min_bet", Label = "Minimum Bet (Gil)", Type = "Number" },
                new GameVariableDefinition { Key = "lane_count", Label = "Number of Racers (2-8)", Type = "Number" },
                new GameVariableDefinition { Key = "track_length", Label = "Track Steps to Finish", Type = "Number" },
                new GameVariableDefinition { Key = "race_interval", Label = "Auto-Race Interval (Seconds)", Type = "Number" },
                new GameVariableDefinition { Key = "standings_every_steps", Label = "Standings Every N Steps (0=off)", Type = "Number" },
                new GameVariableDefinition { Key = "enable_house_commission", Label = "Enable Bank Commission", Type = "Bool" },
                new GameVariableDefinition { Key = "house_rake_percent", Label = "Bank Commission (%)", Type = "Number" },
                new GameVariableDefinition { Key = "derby_jackpot", Label = "Rollover Jackpot (g)", Type = "Number" },
                new GameVariableDefinition { Key = "derby_house_bank", Label = "Bank Total Earnings (g)", Type = "Number" }
            },
            Stages = new List<GameStage> {
                new GameStage {
                    Id = "betting_open",
                    Name = "Accepting Derby Bets",
                    GmDescription = "Players bet with !bet <amount> <lane>. Use !balance to show session balances or !cashout [player] to settle a leaving player.",
                    OnEnterActions = new List<GameActionConfig> {
                        new GameActionConfig {
                            ActionType = "ClearBets",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                { "Scope", "All" },
                                { "ClearLastPayouts", "true" }
                            }
                        },
                        new GameActionConfig {
                            ActionType = "LoadPersistentVariable",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                { "Key", "chocobo_derby_jackpot" },
                                { "TargetVar", "derby_jackpot" },
                                { "DefaultValue", "0" }
                            }
                        },
                        new GameActionConfig {
                            ActionType = "LoadPersistentVariable",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                { "Key", "chocobo_derby_house_bank" },
                                { "TargetVar", "derby_house_bank" },
                                { "DefaultValue", "0" }
                            }
                        },
                        new GameActionConfig {
                            ActionType = "InitChocoboDerby",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                { "LaneCount", "{Var.lane_count}" },
                                { "TrackLength", "{Var.track_length}" },
                                { "JackpotVar", "derby_jackpot" },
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
                                        { "TargetValidator", "DerbyLane" },
                                        { "MinBet", "{Var.min_bet}" },
                                        { "Audience", "PrivateToSender" },
                                        { "ConfirmMessage", "[Chocobo Derby] {Event.Sender} wagers {Bet.Amount}g on #{Bet.Target}!" },
                                        { "InvalidSyntaxMessage", "[Chocobo Derby] Invalid bet. Use !bet <amount> <1..{Var.lane_count}>." },
                                        { "InvalidTargetMessage", "[Chocobo Derby] Invalid racer. Choose a lane from 1 to {Var.lane_count}." },
                                        { "OutOfBoundsMessage", "[Chocobo Derby] Bet must be at least {Var.min_bet}g." }
                                    }
                                }
                            }
                        },
                        CreateStandingsModule(),
                        CreateLedgerSummaryModule(),
                        CreateCashoutModule()
                    },
                    Transitions = new List<GameTransition> {
                        new GameTransition { TargetStageId = "race_running", TriggerType = "Manual", ConditionExpression = "Bets.Count >= 1" }
                    }
                },
                new GameStage {
                    Id = "race_running",
                    Name = "Race in Progress",
                    GmDescription = "Type !race in chat to start automatic progression every 5s (!pause to pause, !standings for current rankings), or roll manually / use !step <lane>.",
                    OnEnterActions = new List<GameActionConfig> {
                        new GameActionConfig {
                            ActionType = "BroadcastMessage",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                { "Message", "[Chocobo Derby] Bets are closed! Bets: {Bets.Pool}g (Jackpot: {Var.derby_jackpot}g) — And they're off! Type !race to launch automatic progression (!pause to pause, !standings for rankings)." }
                            }
                        }
                    },
                    ActiveModules = new List<GameModuleConfig> {
                        CreateHostDiceModule(),
                        CreateManualStepModule(),
                        CreateStartAutoRaceModule(),
                        CreateStandingsModule(),
                        CreateLedgerSummaryModule(),
                        CreateCashoutModule()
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
                    GmDescription = "Automatic rolls are running every 5s (using /dice in Party, Alliance or Free Company, or /random otherwise). Type !pause to pause or !standings to force rankings.",
                    OnEnterActions = new List<GameActionConfig> {
                        new GameActionConfig {
                            ActionType = "BroadcastMessage",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                                { "Message", "[Chocobo Derby] Auto-race started! Rolling every {Var.race_interval}s (!pause to pause, !standings for rankings)." }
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
                        CreateStandingsModule(),
                        new GameModuleConfig {
                            ModuleType = "ChatListener",
                            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Command", "!pause" } },
                            ConditionExpressions = new List<string> { "Event.IsHost == true && Var.derby_has_winner == false" },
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
                    GmDescription = "Race is paused. Type !race to resume, !standings for rankings, !balance for session balances, or !cashout [player] to settle a player.",
                    ActiveModules = new List<GameModuleConfig> {
                        CreateHostDiceModule(),
                        CreateManualStepModule(),
                        CreateStartAutoRaceModule(),
                        CreateStandingsModule(),
                        CreateLedgerSummaryModule(),
                        CreateCashoutModule()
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
                    GmDescription = "A chocobo has crossed the finish line! Use !standings, !balance, or !cashout [player], or advance manually to open the next race.",
                    ActiveModules = new List<GameModuleConfig> {
                        CreateStandingsModule(),
                        CreateLedgerSummaryModule(),
                        CreateCashoutModule()
                    },
                    Transitions = new List<GameTransition> {
                        new GameTransition { TargetStageId = "betting_open", TriggerType = "Manual" }
                    }
                }
            }
        };
    }

    private static Dictionary<string, string> CreateAdvanceParameters(string? laneSource = null) {
        var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
            { "TrackLength", "{Var.track_length}" },
            { "StepSize", "1" },
            { "StandingsInterval", "{Var.standings_every_steps}" },
            { "EnableHouseCommission", "{Var.enable_house_commission}" },
            { "HouseRakePercent", "{Var.house_rake_percent}" },
            { "JackpotVar", "derby_jackpot" },
            { "HouseBankVar", "derby_house_bank" },
            { "PersistentJackpotKey", "chocobo_derby_jackpot" },
            { "PersistentHouseBankKey", "chocobo_derby_house_bank" },
            { "RolloverOnNoWinner", "true" },
            { "ResultPrefix", "[Chocobo Derby]" }
        };

        if (!string.IsNullOrEmpty(laneSource)) parameters["LaneSource"] = laneSource;
        return parameters;
    }

    private static GameModuleConfig CreateHostDiceModule() {
        return new GameModuleConfig {
            ModuleType = "DiceListener",
            ConditionExpressions = new List<string> { "Event.IsHost == true && Event.MaxRoll == Var.lane_count && Var.derby_has_winner == false" },
            OnTriggerActions = new List<GameActionConfig> {
                new GameActionConfig {
                    ActionType = "AdvanceChocoboDerby",
                    Parameters = CreateAdvanceParameters()
                }
            }
        };
    }

    private static GameModuleConfig CreateManualStepModule() {
        return new GameModuleConfig {
            ModuleType = "ChatListener",
            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Command", "!step" } },
            ConditionExpressions = new List<string> { "Event.IsHost == true && Var.derby_has_winner == false" },
            OnTriggerActions = new List<GameActionConfig> {
                new GameActionConfig {
                    ActionType = "AdvanceChocoboDerby",
                    Parameters = CreateAdvanceParameters("{Event.Arg1}")
                }
            }
        };
    }

    private static GameModuleConfig CreateStartAutoRaceModule() {
        return new GameModuleConfig {
            ModuleType = "ChatListener",
            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Command", "!race" } },
            ConditionExpressions = new List<string> { "Event.IsHost == true && Var.derby_has_winner == false" },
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

    private static GameModuleConfig CreateStandingsModule() {
        return new GameModuleConfig {
            ModuleType = "ChatListener",
            Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "Command", "!standings" } },
            OnTriggerActions = new List<GameActionConfig> {
                new GameActionConfig {
                    ActionType = "ChocoboDerbyStandings",
                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                        { "TrackLength", "{Var.track_length}" },
                        { "ResultPrefix", "[Chocobo Derby]" }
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
                    ActionType = "ChocoboDerbyLedger",
                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                        { "Mode", "Summary" },
                        { "ResultPrefix", "[Chocobo Derby]" }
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
                    ActionType = "ChocoboDerbyLedger",
                    Parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) {
                        { "Mode", "Cashout" },
                        { "ResultPrefix", "[Chocobo Derby]" }
                    }
                }
            }
        };
    }
}