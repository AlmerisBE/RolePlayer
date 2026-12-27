namespace RolePlayer.Tests.UI.GameDashboard.Presenters;

using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Plugin.Services;
using NSubstitute;
using RolePlayer.API.GameEvents.Services;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using RolePlayer.Core.GameEngine.Services;
using RolePlayer.Core.GameEngine.Templates;
using RolePlayer.UI.GameDashboard.Presenters;
using System;
using System.Collections.Generic;
using Xunit;

public class CasinoDashboardPresenterTests {
    private static CasinoDashboardPresenter CreatePresenter(
        out ICasinoSessionService mockSession,
        out ICasinoLedgerService ledger,
        out ITargetManager mockTarget,
        out IObjectTable mockObjects) {

        var mockLib = Substitute.For<IGameLibraryService>();
        mockLib.GetAvailableGames().Returns(new List<GameDefinition> {
            new CasinoBlackjackTemplate().Build(),
            new EorzeanRouletteTemplate().Build()
        });

        mockSession = Substitute.For<ICasinoSessionService>();
        mockSession.IsOpen.Returns(true);
        mockSession.Tables.Returns(new List<CasinoTableInstance>());

        ledger = new CasinoLedgerService(new BetAmountParser());
        var mode = new SessionModeCoordinator();
        mockTarget = Substitute.For<ITargetManager>();
        var mockEmotes = Substitute.For<IEmoteCache>();
        mockObjects = Substitute.For<IObjectTable>();
        var mockData = Substitute.For<IDataManager>();

        return new CasinoDashboardPresenter(
            mockLib,
            mockSession,
            ledger,
            mode,
            mockTarget,
            mockEmotes,
            mockObjects,
            mockData,
            new PlayerNameNormalizer(),
            chara => chara.GameObjectId == 2UL ? 56u : 73u,
            worldId => worldId == 56u ? "Phoenix" : "Moogle");
    }

    [Fact]
    public void RequestCloseCasino_WithUnsettledBalances_PromptsConfirmationInsteadOfClosingImmediately() {
        using var presenter = CreatePresenter(out var mockSession, out var ledger, out _, out _);

        ledger.RecordRoundPayouts("Blackjack (!bj)", new RoundPayoutEvent {
            Payouts = new[] {
                new PayoutRecord { PlayerName = "Alice", StakeAmount = 10_000, TotalPayout = 20_000, OutcomeLabel = "Win" }
            }
        });

        presenter.RequestCloseCasino();

        Assert.True(presenter.ShowCloseConfirmation);
        mockSession.DidNotReceive().CloseCasino();

        presenter.ConfirmCloseCasino();
        Assert.False(presenter.ShowCloseConfirmation);
        mockSession.Received(1).CloseCasino();
    }

    [Fact]
    public void FilteredAccounts_FiltersBySearchAndStatusAndPrioritizesCashoutRequests() {
        using var presenter = CreatePresenter(out _, out var ledger, out _, out _);

        ledger.RecordRoundPayouts("Blackjack (!bj)", new RoundPayoutEvent {
            Payouts = new[] {
                new PayoutRecord { PlayerName = "Alice", StakeAmount = 10_000, TotalPayout = 20_000, OutcomeLabel = "Win" },
                new PayoutRecord { PlayerName = "Bob", StakeAmount = 5_000, TotalPayout = 0, OutcomeLabel = "Loss" }
            }
        });
        ledger.RequestCashout("Bob");

        // Default sort puts PendingCashout first
        var ordered = presenter.FilteredAccounts;
        Assert.Equal(2, ordered.Count);
        Assert.Equal("Bob", ordered[0].PlayerName);

        presenter.PlayerStatusFilter = CasinoPlayerStatus.PendingCashout;
        Assert.Single(presenter.FilteredAccounts);
        Assert.Equal("Bob", presenter.FilteredAccounts[0].PlayerName);

        presenter.PlayerStatusFilter = null;
        presenter.PlayerSearchFilter = "ali";
        Assert.Single(presenter.FilteredAccounts);
        Assert.Equal("Alice", presenter.FilteredAccounts[0].PlayerName);
    }

    [Fact]
    public void AssignTargetToSelectedTable_ResolvesCrossWorldTargetName() {
        using var presenter = CreatePresenter(out var mockSession, out _, out var mockTarget, out var mockObjects);

        var tableId = Guid.NewGuid();
        presenter.SelectTable(tableId);

        var local = Substitute.For<IPlayerCharacter>();
        local.GameObjectId.Returns(1UL);
        mockObjects.LocalPlayer.Returns(local);

        var crossWorld = Substitute.For<IPlayerCharacter>();
        crossWorld.GameObjectId.Returns(2UL);
        crossWorld.Name.Returns(new SeString(new TextPayload("Dou King")));
        mockTarget.Target.Returns(crossWorld);

        presenter.AssignTargetToSelectedTable();

        mockSession.Received(1).AssignPlayerToTable("Dou King@Phoenix", tableId);
    }
}
