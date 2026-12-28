namespace RolePlayer.Tests.Core.GameEngine.Services;

using Dalamud.Plugin.Services;
using NSubstitute;
using RolePlayer.Core.Expressions.Services;
using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Engines;
using RolePlayer.Core.GameEngine.Models;
using RolePlayer.Core.GameEngine.Services;
using RolePlayer.Core.GameEngine.Services.Handlers;
using RolePlayer.Core.GameEngine.Templates;
using RolePlayer.Core.Logging.Contracts;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

public class DartsAndHelpAndShoutTests {
    // --- DartsBoard unit tests ---

    [Theory]
    [InlineData("T13", DartRing.Triple, 13, 39)]
    [InlineData("13 triple", DartRing.Triple, 13, 39)]
    [InlineData("triple 13", DartRing.Triple, 13, 39)]
    [InlineData("D16", DartRing.Double, 16, 32)]
    [InlineData("16 double", DartRing.Double, 16, 32)]
    [InlineData("double 16", DartRing.Double, 16, 32)]
    [InlineData("S20", DartRing.Single, 20, 20)]
    [InlineData("20", DartRing.Single, 20, 20)]
    [InlineData("simple 20", DartRing.Single, 20, 20)]
    [InlineData("25", DartRing.OuterBull, 25, 25)]
    [InlineData("outer bull", DartRing.OuterBull, 25, 25)]
    [InlineData("50", DartRing.Bullseye, 50, 50)]
    [InlineData("BULL", DartRing.Bullseye, 50, 50)]
    [InlineData("bullseye", DartRing.Bullseye, 50, 50)]
    public void TryParseTarget_AcceptsCompactAndNaturalTargetFormats(string input, DartRing expectedRing, int expectedSector, int expectedPoints) {
        bool ok = DartsBoard.TryParseTarget(input, out var target, out bool isAuto);

        Assert.True(ok);
        Assert.False(isAuto);
        Assert.Equal(expectedRing, target.Ring);
        Assert.Equal(expectedSector, target.Sector);
        Assert.Equal(expectedPoints, target.Points);
    }

    [Fact]
    public void TryParseTarget_HandlesAutoAndRejectsInvalidInputs() {
        Assert.True(DartsBoard.TryParseTarget("AUTO", out _, out bool isAuto));
        Assert.True(isAuto);

        Assert.False(DartsBoard.TryParseTarget("T25", out _, out _));
        Assert.False(DartsBoard.TryParseTarget("S0", out _, out _));
        Assert.False(DartsBoard.TryParseTarget("D21", out _, out _));
        Assert.False(DartsBoard.TryParseTarget("banana", out _, out _));
    }

    [Fact]
    public void ResolveThrow_DeflectsToOfficialAdjacentSectorsOnDartboard() {
        // On official dartboard, 20 is flanked by 5 (left) and 1 (right)
        var (left, right) = DartsBoard.GetAdjacentSectors(20);
        Assert.Equal(5, left);
        Assert.Equal(1, right);

        Assert.Equal(DartTarget.Triple(20), DartsBoard.ResolveThrow(DartTarget.Triple(20), 90));
        Assert.Equal(DartTarget.Single(20), DartsBoard.ResolveThrow(DartTarget.Triple(20), 50));
        Assert.Equal(DartTarget.Single(1), DartsBoard.ResolveThrow(DartTarget.Triple(20), 20));
        Assert.Equal(DartTarget.Single(5), DartsBoard.ResolveThrow(DartTarget.Triple(20), 10));
        Assert.Equal(DartTarget.Miss, DartsBoard.ResolveThrow(DartTarget.Triple(20), 2));
    }

    [Fact]
    public void EvaluateScore_EnforcesBustRollbackInStraightOutAndDoubleOut() {
        // Straight Out: reaching 0 on Single wins; going negative busts back to turnStartScore
        var straightWin = DartsBoard.EvaluateScore(20, 40, DartTarget.Single(20), doubleOut: false);
        Assert.Equal(DartThrowOutcomeKind.LegWon, straightWin.Kind);
        Assert.Equal(0, straightWin.NewScore);

        var straightBust = DartsBoard.EvaluateScore(15, 35, DartTarget.Single(20), doubleOut: false);
        Assert.Equal(DartThrowOutcomeKind.Bust, straightBust.Kind);
        Assert.Equal(35, straightBust.NewScore);

        // Double Out: reaching 0 on Single is a Bust; landing on 1 is a Bust; reaching 0 on Double or Bullseye wins
        var doubleOutSingleZero = DartsBoard.EvaluateScore(20, 40, DartTarget.Single(20), doubleOut: true);
        Assert.Equal(DartThrowOutcomeKind.Bust, doubleOutSingleZero.Kind);
        Assert.Equal(40, doubleOutSingleZero.NewScore);

        var doubleOutLandOnOne = DartsBoard.EvaluateScore(21, 41, DartTarget.Single(20), doubleOut: true);
        Assert.Equal(DartThrowOutcomeKind.Bust, doubleOutLandOnOne.Kind);
        Assert.Equal(41, doubleOutLandOnOne.NewScore);

        var doubleOutWin = DartsBoard.EvaluateScore(32, 32, DartTarget.Double(16), doubleOut: true);
        Assert.Equal(DartThrowOutcomeKind.LegWon, doubleOutWin.Kind);
        Assert.Equal(0, doubleOutWin.NewScore);

        var bullWin = DartsBoard.EvaluateScore(50, 50, DartTarget.Bullseye, doubleOut: true);
        Assert.Equal(DartThrowOutcomeKind.LegWon, bullWin.Kind);
        Assert.Equal(0, bullWin.NewScore);
    }

    // --- ResolveDartsHandler & StateMachineEngine integration tests ---

    private static StateMachineEngine CreateDartsEngine(
        List<GameBroadcastRequest> broadcasts,
        List<RoundPayoutEvent> payouts,
        GameMessageLanguage language = GameMessageLanguage.English,
        Action<GameDefinition>? customize = null) {

        var parser = new BetAmountParser();
        var handlers = new IGameActionHandler[] {
            new ClearParticipantsHandler(),
            new ClearBetsHandler(),
            new ResolveDartsHandler(parser)
        };
        var exec = new GameActionExecutionService(handlers);
        var cond = new ConditionEvaluatorService(new ExpressionEvaluator());
        var engine = new StateMachineEngine(cond, exec, Substitute.For<IFramework>());

        engine.TargetedBroadcastRequested += req => broadcasts.Add(req);
        engine.PayoutsRecorded += evt => payouts.Add(evt);

        var game = new DartsTemplate().Build();
        customize?.Invoke(game);

        engine.Initialize(new GameSessionConfig {
            Game = game,
            BroadcastChannel = GameChatChannel.Say,
            ListeningChannels = new HashSet<GameChatChannel> { GameChatChannel.Say, GameChatChannel.Tell },
            MessageLanguage = language
        });
        engine.Start();
        return engine;
    }

    [Fact]
    public void DartsTemplate_SoloHostCanPlayBustAndWin() {
        var broadcasts = new List<GameBroadcastRequest>();
        var payouts = new List<RoundPayoutEvent>();

        using var engine = CreateDartsEngine(broadcasts, payouts, GameMessageLanguage.French, g => {
            g.InitialVariables["starting_score"] = 40;
            g.InitialVariables["double_out"] = false;
        });

        // Host registers solo with !play
        engine.ProcessEvent(new ChatGameEvent { Sender = "HostPlayer", Channel = GameChatChannel.Say, Message = "!play" });
        Assert.Single(engine.Participants);

        engine.AdvanceStage(); // -> playing
        Assert.Equal("Playing (X01)", engine.CurrentStageName);

        // Host aims T20 (60 pts) -> roll 95 hits T20 -> 40 - 60 = -20 -> BUST, score restored to 40
        engine.ProcessEvent(new ChatGameEvent { Sender = "HostPlayer", Channel = GameChatChannel.Say, Message = "!aim 20 triple" });
        engine.ProcessEvent(new DiceRollGameEvent { Sender = "HostPlayer", IsLocalPlayer = true, MaxRoll = 100, Roll = 95 });

        Assert.Equal(40, engine.Variables["Score_HostPlayer"]);
        Assert.Contains(broadcasts, b => b.Message.Contains("BUST", StringComparison.OrdinalIgnoreCase));

        // Next turn: auto-aim for 40 in Straight Out is D20 -> roll 95 hits D20 -> 0 -> Victory!
        engine.ProcessEvent(new DiceRollGameEvent { Sender = "HostPlayer", IsLocalPlayer = true, MaxRoll = 100, Roll = 95 });

        Assert.Equal("Match Results & Payout", engine.CurrentStageName);
        Assert.Equal("HostPlayer", engine.Variables["darts_winner"]);
        Assert.Contains(broadcasts, b => b.Message.Contains("VICTOIRE", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void DartsTemplate_TournamentBuyInAndBankCommissionSettlesCorrectly() {
        var broadcasts = new List<GameBroadcastRequest>();
        var payouts = new List<RoundPayoutEvent>();

        using var engine = CreateDartsEngine(broadcasts, payouts, GameMessageLanguage.English, g => {
            g.InitialVariables["starting_score"] = 20;
            g.InitialVariables["entry_fee"] = 10_000L;
            g.InitialVariables["commission_percent"] = 10;
        });

        engine.ProcessEvent(new ChatGameEvent { Sender = "Alice", Channel = GameChatChannel.Say, Message = "!play" });
        engine.ProcessEvent(new ChatGameEvent { Sender = "Bob", Channel = GameChatChannel.Say, Message = "!play" });
        engine.ProcessEvent(new ChatGameEvent { Sender = "Charlie", Channel = GameChatChannel.Say, Message = "!play" });
        Assert.Equal(3, engine.ActiveBets.Count);

        engine.AdvanceStage(); // -> playing

        // Alice auto-aims S20 and rolls 80 -> exact 20 -> wins 30k pot minus 10% (3k) = 27k
        engine.ProcessEvent(new DiceRollGameEvent { Sender = "Alice", MaxRoll = 100, Roll = 80 });

        Assert.Equal("Match Results & Payout", engine.CurrentStageName);
        Assert.Single(payouts);
        Assert.Equal(3_000L, payouts[0].BankCommissionDelta);

        var alicePayout = payouts[0].Payouts.First(p => p.PlayerName == "Alice");
        var bobPayout = payouts[0].Payouts.First(p => p.PlayerName == "Bob");
        Assert.Equal(27_000L, alicePayout.TotalPayout);
        Assert.Equal(17_000L, alicePayout.NetProfit);
        Assert.Equal(-10_000L, bobPayout.NetProfit);
    }

    [Fact]
    public void StateMachineEngine_HelpCommand_RespondsPrivatelyInSelectedLanguageWithInterpolatedVars() {
        var broadcasts = new List<GameBroadcastRequest>();
        var payouts = new List<RoundPayoutEvent>();

        using var engine = CreateDartsEngine(broadcasts, payouts, GameMessageLanguage.French, g => {
            g.InitialVariables["starting_score"] = 301;
        });

        broadcasts.Clear();
        engine.ProcessEvent(new ChatGameEvent { Sender = "Alice", Channel = GameChatChannel.Say, Message = "!help" });

        Assert.Single(broadcasts);
        Assert.Equal(MessageAudience.PrivateToSender, broadcasts[0].Audience);
        Assert.Equal("Alice", broadcasts[0].TargetPlayer);
        Assert.Contains("301", broadcasts[0].Message);
        Assert.Contains("fléchettes", broadcasts[0].Message, StringComparison.OrdinalIgnoreCase);

        // Switch language live to English and query !help again
        engine.MessageLanguage = GameMessageLanguage.English;
        broadcasts.Clear();
        engine.ProcessEvent(new ChatGameEvent { Sender = "Bob", Channel = GameChatChannel.Say, Message = "!help" });

        Assert.Single(broadcasts);
        Assert.Contains("301", broadcasts[0].Message);
        Assert.Contains("3 darts/turn", broadcasts[0].Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CasinoSessionService_HelpAndShoutAdvertisement_RespectLanguagePausedTablesAndMaxLength() {
        var mockBroadcaster = Substitute.For<IChatBroadcaster>();
        var mockWatcher = Substitute.For<IGameEventWatcher>();
        var ledger = new CasinoLedgerService(new BetAmountParser());
        var mode = new SessionModeCoordinator();
        var hostDice = new HostDiceCoordinator();

        var parser = new BetAmountParser();
        var factory = Substitute.For<IGameEngineFactory>();
        factory.CreateEngine("StateMachineEngine").Returns(_ => {
            var handlers = new IGameActionHandler[] {
                new ClearParticipantsHandler(),
                new ClearBetsHandler(),
                new ResolveDartsHandler(parser)
            };
            var exec = new GameActionExecutionService(handlers);
            var cond = new ConditionEvaluatorService(new ExpressionEvaluator());
            return new StateMachineEngine(cond, exec, Substitute.For<IFramework>());
        });

        using var casino = new CasinoSessionService(
            Substitute.For<ILoggerService>(),
            factory,
            new[] { mockWatcher },
            mockBroadcaster,
            ledger,
            hostDice,
            mode);

        casino.MessageLanguage = GameMessageLanguage.English;
        Assert.True(casino.OpenCasino(GameChatChannel.Say, new[] { GameChatChannel.Say, GameChatChannel.Tell }));

        var dartsTable = casino.AddTable(new DartsTemplate().Build(), "darts")!;
        Assert.True(casino.StartTable(dartsTable.TableId));

        // Paused table must be excluded from advertisement
        var pausedTable = casino.AddTable(new DartsTemplate().Build(), "darts2")!;
        Assert.True(casino.StartTable(pausedTable.TableId));
        casino.PauseTable(pausedTable.TableId);

        string ad = casino.BuildAdvertisementMessage("Welcome to The Golden Chocobo!");
        Assert.Contains("Welcome to The Golden Chocobo!", ad);
        Assert.Contains("!join darts", ad);
        Assert.DoesNotContain("!join darts2", ad);
        Assert.True(ad.Length <= 480);

        Assert.True(casino.BroadcastAdvertisement("Welcome to The Golden Chocobo!", GameChatChannel.Shout));
        mockBroadcaster.Received(1).Broadcast(ad, GameChatChannel.Shout);

        // !help darts responds privately with Darts help in selected language
        mockWatcher.EventFired += Raise.Event<Action<GameEvent>>(new ChatGameEvent {
            Sender = "Alice",
            Channel = GameChatChannel.Say,
            Message = "!help darts"
        });
        mockBroadcaster.Received(1).SendTell(
            "Alice",
            Arg.Is<string>(m => m.Contains("[Darts]") && m.Contains("!join darts")),
            GameChatChannel.Say);

        // Switch language to French and query !help casino
        casino.MessageLanguage = GameMessageLanguage.French;
        mockWatcher.EventFired += Raise.Event<Action<GameEvent>>(new ChatGameEvent {
            Sender = "Bob",
            Channel = GameChatChannel.Say,
            Message = "!help casino"
        });
        mockBroadcaster.Received(1).SendTell(
            "Bob",
            Arg.Is<string>(m => m.Contains("Commandes : !tables")),
            GameChatChannel.Say);
    }
}
