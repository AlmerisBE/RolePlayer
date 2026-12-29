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

public class CasinoMultiTableRoutingTests {
    private static (CasinoSessionService Service, IGameEventWatcher Watcher, IChatBroadcaster Broadcaster, ICasinoLedgerService Ledger, ISessionModeCoordinator Mode) CreateHarness() {
        var logger = Substitute.For<ILoggerService>();
        var watcher = Substitute.For<IGameEventWatcher>();
        var broadcaster = Substitute.For<IChatBroadcaster>();
        var amountParser = new BetAmountParser();
        var persistent = Substitute.For<IGamePersistentStateService>();
        var ledger = new CasinoLedgerService(amountParser);
        var hostDice = new HostDiceCoordinator();
        var mode = new SessionModeCoordinator();
        var framework = Substitute.For<IFramework>();
        var evaluator = new ConditionEvaluatorService(new ExpressionEvaluator());

        var handlers = new List<IGameActionHandler> {
            new PlaceBetHandler(amountParser),
            new ClearBetsHandler(),
            new BroadcastMessageHandler(),
            new RollHostDiceHandler(),
            new SetVariableHandler(),
            new AdvanceStageHandler(),
            new LoadPersistentVariableHandler(persistent),
            new SavePersistentVariableHandler(persistent),
            new ResolveCasinoBlackjackHandler(amountParser),
            new ResolveRouletteHandler(amountParser),
            new InitChocoboDerbyHandler(),
            new AdvanceChocoboDerbyHandler(amountParser, persistent),
            new ChocoboDerbyStandingsHandler(),
            new ChocoboDerbyLedgerHandler(amountParser)
        };

        var factory = Substitute.For<IGameEngineFactory>();
        factory.CreateEngine("StateMachineEngine").Returns(_ =>
            new StateMachineEngine(evaluator, new GameActionExecutionService(handlers), framework));

        var service = new CasinoSessionService(
            logger,
            factory,
            new[] { watcher },
            broadcaster,
            ledger,
            hostDice,
            mode);

        return (service, watcher, broadcaster, ledger, mode);
    }

    [Fact]
    public void AddTable_GeneratesAutoUniqueAliasesAndEnforcesSoloMutualExclusion() {
        var (casino, _, _, _, mode) = CreateHarness();
        using var _ = casino;

        Assert.True(casino.OpenCasino(GameChatChannel.Say, new[] { GameChatChannel.Say, GameChatChannel.Tell }));
        Assert.True(mode.IsCasinoActive);
        Assert.False(mode.TryAcquireSolo());

        var bjTemplate = new CasinoBlackjackTemplate().Build();
        var t1 = casino.AddTable(bjTemplate)!;
        var t2 = casino.AddTable(bjTemplate)!;
        var t3 = casino.AddTable(bjTemplate)!;

        Assert.Equal("bj", t1.Alias);
        Assert.Equal("bj1", t2.Alias);
        Assert.Equal("bj2", t3.Alias);

        casino.CloseCasino();
        Assert.False(mode.IsCasinoActive);
        Assert.True(mode.TryAcquireSolo());
    }

    [Fact]
    public void EventRouting_HandlesGlobalCommandsPrefixSeatedTableAndAmbiguity() {
        var (casino, watcher, broadcaster, _, _) = CreateHarness();
        using var _ = casino;

        casino.OpenCasino(GameChatChannel.Say, new[] { GameChatChannel.Say, GameChatChannel.Tell });

        var bjTable = casino.AddTable(new CasinoBlackjackTemplate().Build())!;
        var rouletteTable = casino.AddTable(new EorzeanRouletteTemplate().Build())!;
        casino.StartTable(bjTable.TableId);
        casino.StartTable(rouletteTable.TableId);

        // 1. !tables returns explicit /tell with both tables
        watcher.EventFired += Raise.Event<Action<GameEvent>>(new ChatGameEvent {
            Sender = "Visitor@Phoenix",
            Channel = GameChatChannel.Say,
            Message = "!tables"
        });
        broadcaster.Received(1).SendTell(
            "Visitor@Phoenix",
            Arg.Is<string>(m => m.Contains("!bj") && m.Contains("!roulette")),
            GameChatChannel.Say);

        // 2. Ambiguous !bet without seating or prefix -> explicit /tell help
        watcher.EventFired += Raise.Event<Action<GameEvent>>(new ChatGameEvent {
            Sender = "Alice",
            Channel = GameChatChannel.Say,
            Message = "!bet 10k"
        });
        broadcaster.Received(1).SendTell(
            "Alice",
            Arg.Is<string>(m => m.Contains("Multiple tables") && m.Contains("!bj") && m.Contains("!roulette")),
            GameChatChannel.Say);

        // 3. Priority 2: !join bj seats Alice -> non-prefixed !bet goes to Blackjack
        watcher.EventFired += Raise.Event<Action<GameEvent>>(new ChatGameEvent {
            Sender = "Alice",
            Channel = GameChatChannel.Tell,
            Message = "!join bj"
        });
        watcher.EventFired += Raise.Event<Action<GameEvent>>(new ChatGameEvent {
            Sender = "Alice",
            Channel = GameChatChannel.Tell,
            Message = "!bet 10k"
        });

        Assert.Single(bjTable.Engine!.ActiveBets);
        Assert.Equal(10_000L, bjTable.Engine.ActiveBets[0].Amount);
        Assert.Empty(rouletteTable.Engine!.ActiveBets);

        // 4. Priority 1: !roulette bet 25k red bypasses seating and routes to Roulette!
        watcher.EventFired += Raise.Event<Action<GameEvent>>(new ChatGameEvent {
            Sender = "Alice",
            Channel = GameChatChannel.Say,
            Message = "!roulette bet 25k red"
        });

        Assert.Single(rouletteTable.Engine.ActiveBets);
        Assert.Equal(25_000L, rouletteTable.Engine.ActiveBets[0].Amount);
        Assert.Equal("red", rouletteTable.Engine.ActiveBets[0].TargetOption);

        // 5. Bare !<alias> with no command sends that table's !help instead of being silently ignored
        watcher.EventFired += Raise.Event<Action<GameEvent>>(new ChatGameEvent {
            Sender = "Visitor@Phoenix",
            Channel = GameChatChannel.Say,
            Message = "!roulette"
        });
        broadcaster.Received(1).SendTell(
            "Visitor@Phoenix",
            Arg.Is<string>(m => m.Contains("[Roulette]")),
            GameChatChannel.Say);
    }

    [Fact]
    public void HostDiceCoordinator_RoutesHostRollsExclusivelyToRequestingTableInFifoOrder() {
        var coordinator = new HostDiceCoordinator();
        var tableRoulette = Guid.NewGuid();
        var tableDerby = Guid.NewGuid();
        var tableBj = Guid.NewGuid();

        coordinator.EnqueueHostRoll(tableRoulette, 37, 1);
        coordinator.EnqueueHostRoll(tableDerby, 4, 1);
        coordinator.EnqueueHostRoll(tableBj, 13, 1);

        Assert.True(coordinator.TryConsumeHostRoll(4, out var first));
        Assert.Equal(tableDerby, first);

        Assert.True(coordinator.TryConsumeHostRoll(37, out var second));
        Assert.Equal(tableRoulette, second);

        Assert.True(coordinator.TryConsumeHostRoll(13, out var third));
        Assert.Equal(tableBj, third);

        // No pending request -> returns false (manual roll)
        Assert.False(coordinator.TryConsumeHostRoll(13, out _));
    }
}
