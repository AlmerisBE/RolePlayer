namespace RolePlayer.Tests.UI.GameDashboard.Presenters;

using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Plugin.Services;
using NSubstitute;
using RolePlayer.API.GameEvents.Contracts;
using RolePlayer.API.GameEvents.Services;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using RolePlayer.UI.GameDashboard.Presenters;
using Xunit;

public class GameHostPresenterTests {
    private GameDashboardPresenter CreatePresenter(
        out IGameSessionService mockSession,
        out ITargetManager mockTargetManager,
        out IObjectTable mockObjectTable) {

        var mockLibrary = Substitute.For<IGameLibraryService>();
        mockSession = Substitute.For<IGameSessionService>();
        mockTargetManager = Substitute.For<ITargetManager>();
        var mockEmoteCache = Substitute.For<IEmoteCache>();
        mockObjectTable = Substitute.For<IObjectTable>();
        var mockDataManager = Substitute.For<IDataManager>();
        IPlayerNameNormalizer normalizer = new PlayerNameNormalizer();

        mockSession.CurrentState.Returns(SessionState.Inactive);

        return new GameDashboardPresenter(
            mockLibrary,
            mockSession,
            mockTargetManager,
            mockEmoteCache,
            mockObjectTable,
            mockDataManager,
            normalizer,
            chara => chara.GameObjectId == 2UL ? 56u : 73u,
            worldId => worldId == 56u ? "Phoenix" : "Moogle");
    }

    [Fact]
    public void SelectGame_WhenInactive_UpdatesSelectedGame() {
        using var presenter = this.CreatePresenter(out _, out _, out _);

        var game = new GameDefinition { Name = "Death Roll" };
        presenter.SelectGame(game);

        Assert.Equal(game, presenter.SelectedGame);
    }

    [Fact]
    public void ToggleChannel_WhenInactive_AddsOrRemovesChannel() {
        using var presenter = this.CreatePresenter(out _, out _, out _);

        presenter.ToggleChannel(GameChatChannel.Yell);
        Assert.Contains(GameChatChannel.Yell, presenter.SelectedChannels);

        presenter.ToggleChannel(GameChatChannel.Yell);
        Assert.DoesNotContain(GameChatChannel.Yell, presenter.SelectedChannels);
    }

    [Fact]
    public void AddTarget_WithSameWorldObject_AddsCleanName() {
        using var presenter = this.CreatePresenter(out var mockSession, out var mockTargetManager, out _);

        var mockGameObject = Substitute.For<IGameObject>();
        mockGameObject.Name.Returns(new SeString(new TextPayload("Jane Doe")));
        mockTargetManager.Target.Returns(mockGameObject);

        presenter.AddTarget();

        mockSession.Received(1).AddParticipant("Jane Doe");
    }

    [Fact]
    public void AddTarget_WithCrossWorldPlayerCharacter_AppendsHomeWorldSuffix() {
        using var presenter = this.CreatePresenter(out var mockSession, out var mockTargetManager, out var mockObjectTable);

        var localPlayer = Substitute.For<IPlayerCharacter>();
        localPlayer.GameObjectId.Returns(1UL);
        mockObjectTable.LocalPlayer.Returns(localPlayer);

        var crossWorldTarget = Substitute.For<IPlayerCharacter>();
        crossWorldTarget.GameObjectId.Returns(2UL);
        crossWorldTarget.Name.Returns(new SeString(new TextPayload("Dou King")));
        mockTargetManager.Target.Returns(crossWorldTarget);

        presenter.AddTarget();

        mockSession.Received(1).AddParticipant("Dou King@Phoenix");
    }

    [Fact]
    public void ActiveBetsAndLastRoundPayouts_ExposeSessionPoolAndSettlementRecords() {
        using var presenter = this.CreatePresenter(out var mockSession, out _, out _);

        mockSession.ActiveBets.Returns(new List<PlayerBet> {
            new PlayerBet { PlayerName = "Alice", Amount = 25_000L, TargetOption = "red" },
            new PlayerBet { PlayerName = "Bob", Amount = 75_000L, TargetOption = "black" }
        });
        mockSession.LastRoundPayouts.Returns(new List<PayoutRecord> {
            new PayoutRecord { PlayerName = "Alice", StakeAmount = 25_000L, TotalPayout = 50_000L, OutcomeLabel = "Win (2x)" }
        });

        Assert.Equal(100_000L, presenter.TotalBetPool);
        Assert.Equal(2, presenter.ActiveBets.Count);
        Assert.Single(presenter.LastRoundPayouts);
    }
}