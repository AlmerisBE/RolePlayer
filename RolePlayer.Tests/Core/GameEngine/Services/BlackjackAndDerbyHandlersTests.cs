namespace RolePlayer.Tests.Core.GameEngine.Services;

using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using RolePlayer.Core.GameEngine.Services;
using RolePlayer.Core.GameEngine.Services.Handlers;
using System.Collections.Generic;
using System.Linq;
using Xunit;

public class BlackjackAndDerbyHandlersTests {
    private static GameActionExecutionService CreateExecutionService(out List<string> broadcasts) {
        var parser = new BetAmountParser();
        var handlers = new List<IGameActionHandler> {
            new PlaceBetHandler(parser),
            new ClearBetsHandler(),
            new ResolveCasinoBlackjackHandler(parser),
            new InitChocoboDerbyHandler(),
            new AdvanceChocoboDerbyHandler(parser)
        };

        var exec = new GameActionExecutionService(handlers);
        var captured = new List<string>();
        exec.BroadcastRequested += msg => captured.Add(msg);
        broadcasts = captured;
        return exec;
    }

    [Fact]
    public void ResolveCasinoBlackjack_EvaluatesSoftAceDoubleDownDealerTurnAndPayouts() {
        var exec = CreateExecutionService(out var broadcasts);
        var context = new GameSessionContext();

        var placeBet = new GameActionConfig {
            ActionType = "PlaceBet",
            Parameters = new Dictionary<string, string> { { "RequireTarget", "false" }, { "ReplaceExisting", "true" } }
        };

        context.CurrentEvent = new ChatGameEvent { Sender = "Alice", Message = "!bet 10k" };
        exec.Execute(placeBet, context);

        context.CurrentEvent = new ChatGameEvent { Sender = "Bob", Message = "!bet 20k" };
        exec.Execute(placeBet, context);

        var initAction = new GameActionConfig {
            ActionType = "ResolveCasinoBlackjack",
            Parameters = new Dictionary<string, string> { { "Mode", "InitRound" } }
        };
        exec.Execute(initAction, context);

        var hitAction = new GameActionConfig {
            ActionType = "ResolveCasinoBlackjack",
            Parameters = new Dictionary<string, string> { { "Mode", "PlayerHit" } }
        };
        var doubleAction = new GameActionConfig {
            ActionType = "ResolveCasinoBlackjack",
            Parameters = new Dictionary<string, string> { { "Mode", "PlayerDouble" } }
        };

        context.CurrentEvent = new DiceRollGameEvent { Sender = "Alice", Roll = 1, MaxRoll = 13 };
        exec.Execute(hitAction, context);
        context.CurrentEvent = new DiceRollGameEvent { Sender = "Alice", Roll = 9, MaxRoll = 13 };
        exec.Execute(hitAction, context);
        Assert.Equal(20, context.Variables["bj_last_total"]);

        context.CurrentEvent = new ChatGameEvent { Sender = "Alice", Message = "!stand" };
        exec.Execute(new GameActionConfig {
            ActionType = "ResolveCasinoBlackjack",
            Parameters = new Dictionary<string, string> { { "Mode", "PlayerStand" } }
        }, context);

        context.CurrentEvent = new DiceRollGameEvent { Sender = "Bob", Roll = 8, MaxRoll = 13 };
        exec.Execute(hitAction, context);
        context.CurrentEvent = new DiceRollGameEvent { Sender = "Bob", Roll = 3, MaxRoll = 13 };
        exec.Execute(hitAction, context);
        context.CurrentEvent = new DiceRollGameEvent { Sender = "Bob", Roll = 7, MaxRoll = 13 };
        exec.Execute(doubleAction, context);
        Assert.Equal(18, context.Variables["bj_last_total"]);

        var dealerDraw = new GameActionConfig {
            ActionType = "ResolveCasinoBlackjack",
            Parameters = new Dictionary<string, string> { { "Mode", "DealerDraw" } }
        };
        context.CurrentEvent = new DiceRollGameEvent { Sender = "Dealer", Roll = 10, MaxRoll = 13, IsLocalPlayer = true };
        exec.Execute(dealerDraw, context);
        context.CurrentEvent = new DiceRollGameEvent { Sender = "Dealer", Roll = 9, MaxRoll = 13, IsLocalPlayer = true };
        exec.Execute(dealerDraw, context);

        var settleAction = new GameActionConfig {
            ActionType = "ResolveCasinoBlackjack",
            Parameters = new Dictionary<string, string> {
                { "Mode", "Settle" },
                { "BlackjackMultiplier", "2.5" },
                { "WinMultiplier", "2.0" },
                { "PushMultiplier", "1.0" }
            }
        };
        exec.Execute(settleAction, context);

        var alicePayout = context.LastRoundPayouts.First(p => p.PlayerName == "Alice");
        var bobPayout = context.LastRoundPayouts.First(p => p.PlayerName == "Bob");

        Assert.Equal(20_000L, alicePayout.TotalPayout);
        Assert.Equal(0L, bobPayout.TotalPayout);
        Assert.Equal(40_000L, bobPayout.StakeAmount);
        Assert.NotEmpty(broadcasts);
    }

    [Fact]
    public void ChocoboDerby_AdvancesRacersToFinishAndDistributesPariMutuelPool() {
        var exec = CreateExecutionService(out var broadcasts);
        var context = new GameSessionContext();

        exec.Execute(new GameActionConfig {
            ActionType = "InitChocoboDerby",
            Parameters = new Dictionary<string, string> {
                { "LaneCount", "2" },
                { "TrackLength", "4" },
                { "RacerNames", "Swiftwing, Ironhoof" }
            }
        }, context);

        var placeBet = new GameActionConfig {
            ActionType = "PlaceBet",
            Parameters = new Dictionary<string, string> { { "RequireTarget", "true" } }
        };

        context.CurrentEvent = new ChatGameEvent { Sender = "Alice", Message = "!bet 100k 1" };
        exec.Execute(placeBet, context);
        context.CurrentEvent = new ChatGameEvent { Sender = "Bob", Message = "!bet 100k 1" };
        exec.Execute(placeBet, context);
        context.CurrentEvent = new ChatGameEvent { Sender = "Claire", Message = "!bet 100k 2" };
        exec.Execute(placeBet, context);

        var advanceAction = new GameActionConfig {
            ActionType = "AdvanceChocoboDerby",
            Parameters = new Dictionary<string, string> { { "TrackLength", "4" }, { "StepSize", "1" } }
        };

        context.CurrentEvent = new DiceRollGameEvent { Sender = "Host", Roll = 1, MaxRoll = 2, IsLocalPlayer = true };
        for (int i = 0; i < 4; i++) exec.Execute(advanceAction, context);

        Assert.Equal(true, context.Variables["derby_has_winner"]);
        Assert.Equal("Swiftwing", context.Variables["derby_winner_name"]);
        Assert.Empty(context.ActiveBets);

        Assert.Equal(150_000L, context.LastRoundPayouts.First(p => p.PlayerName == "Alice").TotalPayout);
        Assert.Equal(150_000L, context.LastRoundPayouts.First(p => p.PlayerName == "Bob").TotalPayout);
        Assert.Equal(0L, context.LastRoundPayouts.First(p => p.PlayerName == "Claire").TotalPayout);
        Assert.Contains("Swiftwing", broadcasts.Last());
    }

    [Theory]
    [InlineData(GameChatChannel.Party, "/dice party 4")]
    [InlineData(GameChatChannel.Alliance, "/dice alliance 4")]
    [InlineData(GameChatChannel.FreeCompany, "/dice freecompany 4")]
    [InlineData(GameChatChannel.Say, "/random 4")]
    public void ChocoboDerbyTemplate_RaceAndPauseCommands_AutomateRollsEvery5SecondsUntilVictory(
        GameChatChannel broadcastChannel,
        string expectedRollCommand) {

        var parser = new BetAmountParser();
        var handlers = new List<IGameActionHandler> {
            new ClearBetsHandler(),
            new PlaceBetHandler(parser),
            new InitChocoboDerbyHandler(),
            new AdvanceChocoboDerbyHandler(parser),
            new BroadcastMessageHandler(),
            new SetVariableHandler(),
            new RollHostDiceHandler()
        };

        var actionService = new GameActionExecutionService(handlers);
        var evaluator = new RolePlayer.Core.GameEngine.Services.ConditionEvaluatorService(
            new RolePlayer.Core.Expressions.Services.ExpressionEvaluator());
        var framework = NSubstitute.Substitute.For<Dalamud.Plugin.Services.IFramework>();

        var nowUtc = new System.DateTime(2026, 1, 1, 12, 0, 0, System.DateTimeKind.Utc);
        var broadcasts = new List<string>();

        using var engine = new RolePlayer.Core.GameEngine.Engines.StateMachineEngine(
            evaluator, actionService, framework, () => nowUtc);
        engine.BroadcastRequested += msg => broadcasts.Add(msg);

        var game = new RolePlayer.Core.GameEngine.Templates.ChocoboDerbyTemplate().Build();
        game.InitialVariables["track_length"] = 4;

        engine.Initialize(new GameSessionConfig {
            Game = game,
            BroadcastChannel = broadcastChannel,
            ListeningChannels = new HashSet<GameChatChannel> { broadcastChannel }
        });

        engine.Start();
        engine.ProcessEvent(new ChatGameEvent { Sender = "Alice", Message = "!bet 10k 1", Channel = broadcastChannel });
        engine.AdvanceStage();
        Assert.Equal("Race in Progress", engine.CurrentStageName);

        broadcasts.Clear();

        // Non-host player cannot trigger !race or !step
        engine.ProcessEvent(new ChatGameEvent { Sender = "Alice", Message = "!race", Channel = broadcastChannel, IsLocalPlayer = false });
        engine.ProcessEvent(new ChatGameEvent { Sender = "Alice", Message = "!step 1", Channel = broadcastChannel, IsLocalPlayer = false });
        Assert.Equal("Race in Progress", engine.CurrentStageName);
        Assert.Empty(broadcasts);

        // !race triggers automatic mode and immediately rolls once
        engine.ProcessEvent(new ChatGameEvent { Sender = "Host", Message = "!race", Channel = broadcastChannel, IsLocalPlayer = true });
        Assert.Equal("Race in Progress (Auto)", engine.CurrentStageName);
        Assert.Equal(1, broadcasts.Count(m => m == expectedRollCommand));
        Assert.Single(engine.RemainingTimers);

        // After 5 seconds, repeating timer triggers another roll
        nowUtc = nowUtc.AddSeconds(5);
        framework.Update += NSubstitute.Raise.Event<Dalamud.Plugin.Services.IFramework.OnUpdateDelegate>(framework);
        Assert.Equal(2, broadcasts.Count(m => m == expectedRollCommand));

        // !pause stops the automatic progression (host only)
        engine.ProcessEvent(new ChatGameEvent { Sender = "Host", Message = "!pause", Channel = broadcastChannel, IsLocalPlayer = true });
        Assert.Equal("Race Paused", engine.CurrentStageName);
        Assert.Empty(engine.RemainingTimers);

        nowUtc = nowUtc.AddSeconds(15);
        framework.Update += NSubstitute.Raise.Event<Dalamud.Plugin.Services.IFramework.OnUpdateDelegate>(framework);
        Assert.Equal(2, broadcasts.Count(m => m == expectedRollCommand));

        // !race resumes automatic progression
        engine.ProcessEvent(new ChatGameEvent { Sender = "Host", Message = "!race", Channel = broadcastChannel, IsLocalPlayer = true });
        Assert.Equal("Race in Progress (Auto)", engine.CurrentStageName);
        Assert.Equal(3, broadcasts.Count(m => m == expectedRollCommand));

        // Advance lane 1 to finish line -> transitions to Race Finished and stops timer
        for (int i = 0; i < 4; i++) {
            engine.ProcessEvent(new DiceRollGameEvent { Sender = "Host", Roll = 1, MaxRoll = 4, IsLocalPlayer = true });
        }

        Assert.Equal("Race Finished", engine.CurrentStageName);
        Assert.Empty(engine.RemainingTimers);

        nowUtc = nowUtc.AddSeconds(15);
        framework.Update += NSubstitute.Raise.Event<Dalamud.Plugin.Services.IFramework.OnUpdateDelegate>(framework);
        Assert.Equal(3, broadcasts.Count(m => m == expectedRollCommand));
    }

    [Fact]
    public void ResolveCasinoBlackjack_DoubleChatCommandDoublesBetAndAutoStandsOnNextRoll_AndZeroCardHandRefunds() {
        var exec = CreateExecutionService(out _);
        var context = new GameSessionContext();

        var placeBet = new GameActionConfig {
            ActionType = "PlaceBet",
            Parameters = new Dictionary<string, string> { { "RequireTarget", "false" }, { "ReplaceExisting", "true" } }
        };
        context.CurrentEvent = new ChatGameEvent { Sender = "Alice", Message = "!bet 10k" };
        exec.Execute(placeBet, context);
        context.CurrentEvent = new ChatGameEvent { Sender = "IdleBob", Message = "!bet 10k" };
        exec.Execute(placeBet, context);

        exec.Execute(new GameActionConfig { ActionType = "ResolveCasinoBlackjack", Parameters = new Dictionary<string, string> { { "Mode", "InitRound" } } }, context);

        var hitAction = new GameActionConfig { ActionType = "ResolveCasinoBlackjack", Parameters = new Dictionary<string, string> { { "Mode", "PlayerHit" } } };
        var doubleAction = new GameActionConfig { ActionType = "ResolveCasinoBlackjack", Parameters = new Dictionary<string, string> { { "Mode", "PlayerDouble" } } };

        context.CurrentEvent = new DiceRollGameEvent { Sender = "Alice", Roll = 6, MaxRoll = 13 };
        exec.Execute(hitAction, context);
        context.CurrentEvent = new DiceRollGameEvent { Sender = "Alice", Roll = 5, MaxRoll = 13 };
        exec.Execute(hitAction, context);

        // !double with unexpected argument is rejected without doubling the bet
        context.CurrentEvent = new ChatGameEvent { Sender = "Alice", Message = "!double 50k" };
        exec.Execute(doubleAction, context);
        Assert.Equal(10_000L, context.ActiveBets.First(b => b.PlayerName == "Alice").Amount);

        // !stand without active bet is rejected
        context.CurrentEvent = new ChatGameEvent { Sender = "Bystander", Message = "!stand" };
        exec.Execute(new GameActionConfig { ActionType = "ResolveCasinoBlackjack", Parameters = new Dictionary<string, string> { { "Mode", "PlayerStand" } } }, context);
        Assert.Equal("Alice", context.Variables["bj_last_player"]);

        // !double via ChatGameEvent doubles bet and arms PendingDouble
        context.CurrentEvent = new ChatGameEvent { Sender = "Alice", Message = "!double" };
        exec.Execute(doubleAction, context);
        Assert.Equal(20_000L, context.ActiveBets.First(b => b.PlayerName == "Alice").Amount);

        // Next /random 13 draws 10 (total 21) and auto-stands; subsequent roll is ignored
        context.CurrentEvent = new DiceRollGameEvent { Sender = "Alice", Roll = 10, MaxRoll = 13 };
        exec.Execute(hitAction, context);
        context.CurrentEvent = new DiceRollGameEvent { Sender = "Alice", Roll = 10, MaxRoll = 13 };
        exec.Execute(hitAction, context);
        Assert.Equal(21, context.Variables["bj_last_total"]);

        // Dealer busts (10 + 6 + 10 = 26)
        var dealerDraw = new GameActionConfig { ActionType = "ResolveCasinoBlackjack", Parameters = new Dictionary<string, string> { { "Mode", "DealerDraw" } } };
        context.CurrentEvent = new DiceRollGameEvent { Sender = "Dealer", Roll = 10, MaxRoll = 13, IsLocalPlayer = true };
        exec.Execute(dealerDraw, context);
        context.CurrentEvent = new DiceRollGameEvent { Sender = "Dealer", Roll = 6, MaxRoll = 13, IsLocalPlayer = true };
        exec.Execute(dealerDraw, context);
        context.CurrentEvent = new DiceRollGameEvent { Sender = "Dealer", Roll = 10, MaxRoll = 13, IsLocalPlayer = true };
        exec.Execute(dealerDraw, context);

        exec.Execute(new GameActionConfig { ActionType = "ResolveCasinoBlackjack", Parameters = new Dictionary<string, string> { { "Mode", "Settle" } } }, context);

        var alice = context.LastRoundPayouts.First(p => p.PlayerName == "Alice");
        var idleBob = context.LastRoundPayouts.First(p => p.PlayerName == "IdleBob");

        Assert.Equal(20_000L, alice.StakeAmount);
        Assert.Equal(40_000L, alice.TotalPayout);
        Assert.Equal(10_000L, idleBob.TotalPayout); // Refunded, not 2x win
        Assert.Equal("No Hand (Refund)", idleBob.OutcomeLabel);
    }

    [Fact]
    public void ChocoboDerby_BankCommissionAndRolloverJackpot_AccumulatesOnLossAndPaysOutOnNextWin() {
        var parser = new BetAmountParser();
        var persistentState = NSubstitute.Substitute.For<IGamePersistentStateService>();
        var handlers = new List<IGameActionHandler> {
            new PlaceBetHandler(parser),
            new InitChocoboDerbyHandler(),
            new AdvanceChocoboDerbyHandler(parser, persistentState)
        };

        var exec = new GameActionExecutionService(handlers);
        var broadcasts = new List<string>();
        exec.BroadcastRequested += msg => broadcasts.Add(msg);

        var context = new GameSessionContext();
        context.Variables["enable_house_commission"] = true;
        context.Variables["house_rake_percent"] = 10;
        context.Variables["derby_jackpot"] = 0L;
        context.Variables["derby_house_bank"] = 0L;

        var advanceWithBank = new GameActionConfig {
            ActionType = "AdvanceChocoboDerby",
            Parameters = new Dictionary<string, string> {
                { "TrackLength", "4" },
                { "StepSize", "4" },
                { "EnableHouseCommission", "{Var.enable_house_commission}" },
                { "HouseRakePercent", "{Var.house_rake_percent}" },
                { "JackpotVar", "derby_jackpot" },
                { "HouseBankVar", "derby_house_bank" },
                { "PersistentJackpotKey", "chocobo_derby_jackpot" },
                { "PersistentHouseBankKey", "chocobo_derby_house_bank" },
                { "RolloverOnNoWinner", "true" }
            }
        };

        var placeBet = new GameActionConfig {
            ActionType = "PlaceBet",
            Parameters = new Dictionary<string, string> { { "RequireTarget", "true" } }
        };

        // Race 1: solo player bets 10,000g on #3, #1 wins -> 10% bank cut (1,000g), 9,000g rolls over
        exec.Execute(new GameActionConfig {
            ActionType = "InitChocoboDerby",
            Parameters = new Dictionary<string, string> { { "LaneCount", "4" }, { "TrackLength", "4" }, { "JackpotVar", "derby_jackpot" } }
        }, context);
        context.CurrentEvent = new ChatGameEvent { Sender = "Ysaline", Message = "!bet 10k 3" };
        exec.Execute(placeBet, context);

        context.CurrentEvent = new DiceRollGameEvent { Sender = "Host", Roll = 1, MaxRoll = 4, IsLocalPlayer = true };
        exec.Execute(advanceWithBank, context);

        Assert.Equal(1_000L, context.Variables["derby_house_bank"]);
        Assert.Equal(9_000L, context.Variables["derby_jackpot"]);
        Assert.Equal(-10_000L, context.LastRoundPayouts.Single().NetProfit);
        Assert.Contains("Ysaline: -10,000g", broadcasts.Last());
        Assert.Contains("Bank: +1,000g", broadcasts.Last());
        Assert.Contains("Jackpot rollover: 9,000g", broadcasts.Last());
        NSubstitute.Received.InOrder(() => {
            persistentState.SetValue("chocobo_derby_house_bank", "1000");
            persistentState.SetValue("chocobo_derby_jackpot", "9000");
        });

        // Race 2: Alice bets 10k on #2, Bob bets 10k on #4, #2 wins -> 2,000g bank cut (total 3,000g), Alice gets 27,000g (+17,000g net), jackpot resets to 0
        exec.Execute(new GameActionConfig {
            ActionType = "InitChocoboDerby",
            Parameters = new Dictionary<string, string> { { "LaneCount", "4" }, { "TrackLength", "4" }, { "JackpotVar", "derby_jackpot" } }
        }, context);
        Assert.Contains("Jackpot: 9,000g", broadcasts.Last());

        context.CurrentEvent = new ChatGameEvent { Sender = "Alice", Message = "!bet 10k 2" };
        exec.Execute(placeBet, context);
        context.CurrentEvent = new ChatGameEvent { Sender = "Bob", Message = "!bet 10k 4" };
        exec.Execute(placeBet, context);

        context.CurrentEvent = new DiceRollGameEvent { Sender = "Host", Roll = 2, MaxRoll = 4, IsLocalPlayer = true };
        exec.Execute(advanceWithBank, context);

        Assert.Equal(3_000L, context.Variables["derby_house_bank"]);
        Assert.Equal(0L, context.Variables["derby_jackpot"]);
        Assert.Equal(27_000L, context.LastRoundPayouts.First(p => p.PlayerName == "Alice").TotalPayout);
        Assert.Equal(17_000L, context.LastRoundPayouts.First(p => p.PlayerName == "Alice").NetProfit);
        Assert.Equal(-10_000L, context.LastRoundPayouts.First(p => p.PlayerName == "Bob").NetProfit);
        Assert.Contains("Bob: -10,000g", broadcasts.Last());
    }

    [Fact]
    public void ChocoboDerby_WhenBankCommissionDisabled_RollsOverFullPotWithoutHouseCut() {
        var parser = new BetAmountParser();
        var handlers = new List<IGameActionHandler> {
            new PlaceBetHandler(parser),
            new InitChocoboDerbyHandler(),
            new AdvanceChocoboDerbyHandler(parser)
        };

        var exec = new GameActionExecutionService(handlers);
        var broadcasts = new List<string>();
        exec.BroadcastRequested += msg => broadcasts.Add(msg);

        var context = new GameSessionContext();
        context.Variables["enable_house_commission"] = false;
        context.Variables["house_rake_percent"] = 10;
        context.Variables["derby_jackpot"] = 0L;
        context.Variables["derby_house_bank"] = 0L;

        exec.Execute(new GameActionConfig {
            ActionType = "InitChocoboDerby",
            Parameters = new Dictionary<string, string> { { "LaneCount", "4" }, { "TrackLength", "4" }, { "JackpotVar", "derby_jackpot" } }
        }, context);

        context.CurrentEvent = new ChatGameEvent { Sender = "Ysaline", Message = "!bet 10k 3" };
        exec.Execute(new GameActionConfig {
            ActionType = "PlaceBet",
            Parameters = new Dictionary<string, string> { { "RequireTarget", "true" } }
        }, context);

        context.CurrentEvent = new DiceRollGameEvent { Sender = "Host", Roll = 1, MaxRoll = 4, IsLocalPlayer = true };
        exec.Execute(new GameActionConfig {
            ActionType = "AdvanceChocoboDerby",
            Parameters = new Dictionary<string, string> {
                { "TrackLength", "4" },
                { "StepSize", "4" },
                { "EnableHouseCommission", "{Var.enable_house_commission}" },
                { "HouseRakePercent", "{Var.house_rake_percent}" },
                { "JackpotVar", "derby_jackpot" },
                { "HouseBankVar", "derby_house_bank" },
                { "RolloverOnNoWinner", "true" }
            }
        }, context);

        Assert.Equal(0L, context.Variables["derby_house_bank"]);
        Assert.Equal(10_000L, context.Variables["derby_jackpot"]);
        Assert.DoesNotContain("Bank:", broadcasts.Last());
        Assert.Contains("Jackpot rollover: 10,000g", broadcasts.Last());
    }

    [Fact]
    public void ChocoboDerbyLedger_TracksMultiRaceBalancesAndAllowsMidSessionCashout() {
        var parser = new BetAmountParser();
        var handlers = new List<IGameActionHandler> {
            new PlaceBetHandler(parser),
            new InitChocoboDerbyHandler(),
            new AdvanceChocoboDerbyHandler(parser),
            new ChocoboDerbyLedgerHandler(parser)
        };

        var exec = new GameActionExecutionService(handlers);
        var broadcasts = new List<string>();
        exec.BroadcastRequested += msg => broadcasts.Add(msg);

        var context = new GameSessionContext();
        context.Variables["enable_house_commission"] = true;
        context.Variables["house_rake_percent"] = 10;
        context.Variables["derby_jackpot"] = 0L;
        context.Variables["derby_house_bank"] = 0L;
        context.Variables["derby_session_house_bank"] = 0L;

        var placeBet = new GameActionConfig {
            ActionType = "PlaceBet",
            Parameters = new Dictionary<string, string> { { "RequireTarget", "true" } }
        };
        var advance = new GameActionConfig {
            ActionType = "AdvanceChocoboDerby",
            Parameters = new Dictionary<string, string> {
                { "TrackLength", "4" },
                { "StepSize", "4" },
                { "EnableHouseCommission", "{Var.enable_house_commission}" },
                { "HouseRakePercent", "{Var.house_rake_percent}" },
                { "JackpotVar", "derby_jackpot" },
                { "HouseBankVar", "derby_house_bank" },
                { "RolloverOnNoWinner", "true" }
            }
        };

        // Race 1: Alice 10k on #1, Bob 10k on #2 -> #1 wins (bank +2k, Alice +8k net, Bob -10k net)
        exec.Execute(new GameActionConfig {
            ActionType = "InitChocoboDerby",
            Parameters = new Dictionary<string, string> { { "LaneCount", "4" }, { "TrackLength", "4" } }
        }, context);
        context.CurrentEvent = new ChatGameEvent { Sender = "Alice", Message = "!bet 10k 1" };
        exec.Execute(placeBet, context);
        context.CurrentEvent = new ChatGameEvent { Sender = "Bob", Message = "!bet 10k 2" };
        exec.Execute(placeBet, context);
        context.CurrentEvent = new DiceRollGameEvent { Sender = "Host", Roll = 1, MaxRoll = 4, IsLocalPlayer = true };
        exec.Execute(advance, context);

        // !balance broadcasts cumulative session ledger
        context.CurrentEvent = new ChatGameEvent { Sender = "Host", Message = "!balance" };
        exec.Execute(new GameActionConfig {
            ActionType = "ChocoboDerbyLedger",
            Parameters = new Dictionary<string, string> { { "Mode", "Summary" } }
        }, context);

        Assert.Contains("Alice: +8,000g", broadcasts.Last());
        Assert.Contains("Bob: -10,000g", broadcasts.Last());
        Assert.Contains("Bank: +2,000g", broadcasts.Last());

        // Bob leaves mid-session via !cashout -> Bob is settled (0g) while Alice keeps +8,000g
        context.CurrentEvent = new ChatGameEvent { Sender = "Bob", Message = "!cashout" };
        exec.Execute(new GameActionConfig {
            ActionType = "ChocoboDerbyLedger",
            Parameters = new Dictionary<string, string> { { "Mode", "Cashout" } }
        }, context);

        Assert.Contains("Cashout Bob: Player owes 10,000g to Bank", broadcasts.Last());

        var ledger = Assert.IsType<Dictionary<string, long>>(context.Variables["__derby_player_ledger"]);
        Assert.Equal(0L, ledger["Bob"]);
        Assert.Equal(8_000L, ledger["Alice"]);

        // !balance now only lists Alice (unsettled) and keeps Bank +2,000g
        context.CurrentEvent = new ChatGameEvent { Sender = "Host", Message = "!balance" };
        exec.Execute(new GameActionConfig {
            ActionType = "ChocoboDerbyLedger",
            Parameters = new Dictionary<string, string> { { "Mode", "Summary" } }
        }, context);

        Assert.Contains("Alice: +8,000g", broadcasts.Last());
        Assert.DoesNotContain("Bob:", broadcasts.Last());
        Assert.Contains("Bank: +2,000g", broadcasts.Last());
    }

    [Fact]
    public void ChocoboDerbyStandings_BroadcastsPeriodicallyEveryNStepsAndOnDemand() {
        var parser = new BetAmountParser();
        var handlers = new List<IGameActionHandler> {
            new InitChocoboDerbyHandler(),
            new AdvanceChocoboDerbyHandler(parser),
            new ChocoboDerbyStandingsHandler()
        };

        var exec = new GameActionExecutionService(handlers);
        var broadcasts = new List<string>();
        exec.BroadcastRequested += msg => broadcasts.Add(msg);

        var context = new GameSessionContext();
        exec.Execute(new GameActionConfig {
            ActionType = "InitChocoboDerby",
            Parameters = new Dictionary<string, string> {
                { "LaneCount", "4" },
                { "TrackLength", "6" },
                { "RacerNames", "Alpha, Beta, Gamma, Delta" }
            }
        }, context);
        broadcasts.Clear();

        var advance = new GameActionConfig {
            ActionType = "AdvanceChocoboDerby",
            Parameters = new Dictionary<string, string> {
                { "TrackLength", "6" },
                { "StepSize", "1" },
                { "StandingsInterval", "2" }
            }
        };

        // Step 1: lane 2 advances -> no standings yet
        context.CurrentEvent = new DiceRollGameEvent { Sender = "Host", Roll = 2, MaxRoll = 4, IsLocalPlayer = true };
        exec.Execute(advance, context);
        Assert.Single(broadcasts);

        // Step 2: lane 2 advances again -> periodic standings fires (2nd step)
        context.CurrentEvent = new DiceRollGameEvent { Sender = "Host", Roll = 2, MaxRoll = 4, IsLocalPlayer = true };
        exec.Execute(advance, context);
        Assert.Equal(3, broadcasts.Count);
        Assert.Contains("Standings: 1st #2 Beta (2/6) | 2nd #1 Alpha (0/6) | 2nd #3 Gamma (0/6) | 2nd #4 Delta (0/6)", broadcasts.Last());

        // Step 3: lane 4 advances -> no periodic standings
        broadcasts.Clear();
        context.CurrentEvent = new DiceRollGameEvent { Sender = "Host", Roll = 4, MaxRoll = 4, IsLocalPlayer = true };
        exec.Execute(advance, context);
        Assert.Single(broadcasts);

        // Force standings via !standings handler
        exec.Execute(new GameActionConfig {
            ActionType = "ChocoboDerbyStandings",
            Parameters = new Dictionary<string, string> { { "TrackLength", "6" } }
        }, context);
        Assert.Equal(2, broadcasts.Count);
        Assert.Contains("Standings: 1st #2 Beta (2/6) | 2nd #4 Delta (1/6) | 3rd #1 Alpha (0/6) | 3rd #3 Gamma (0/6)", broadcasts.Last());
    }
}