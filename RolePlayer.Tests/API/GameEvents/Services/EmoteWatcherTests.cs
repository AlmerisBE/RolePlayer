namespace RolePlayer.Tests.API.GameEvents.Services;

using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Plugin.Services;
using NSubstitute;
using RolePlayer.API.GameEvents.Contracts;
using RolePlayer.API.GameEvents.Services;
using RolePlayer.Core.GameEngine.Models;
using System.Collections.Generic;
using Xunit;

public class EmoteWatcherTests {
    [Fact]
    public void OnFrameworkUpdate_SkipsNameResolutionWhenIdleAndFiresOnlyOnEmoteTransitions() {
        var objectTable = Substitute.For<IObjectTable>();
        var framework = Substitute.For<IFramework>();
        var normalizer = Substitute.For<IPlayerNameNormalizer>();
        var dataManager = Substitute.For<IDataManager>();

        normalizer.Normalize(Arg.Any<string>()).Returns(ci => ci.Arg<string>());

        var localPlayer = Substitute.For<IPlayerCharacter>();
        localPlayer.GameObjectId.Returns(100UL);
        localPlayer.Name.Returns(new SeString(new TextPayload("Ysaline")));
        objectTable.LocalPlayer.Returns(localPlayer);

        var players = new List<IGameObject> { localPlayer };
        objectTable.GetEnumerator().Returns(ci => players.GetEnumerator());

        uint activeEmoteId = 0;
        using var watcher = new EmoteWatcher(
            objectTable,
            framework,
            normalizer,
            dataManager,
            chara => activeEmoteId,
            chara => 73u,
            worldId => "Moogle");

        watcher.SetParticipants(new[] { "Ysaline" });
        watcher.Start();

        var firedEvents = new List<EmoteGameEvent>();
        watcher.EventFired += e => firedEvents.Add((EmoteGameEvent)e);

        // Tick 1: player is idle (emote 0) -> zero name normalization, zero events
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        Assert.Empty(firedEvents);
        normalizer.DidNotReceiveWithAnyArgs().Normalize(default!);

        // Tick 2: player starts emote 50 -> normalized once and event fired
        activeEmoteId = 50;
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        Assert.Single(firedEvents);
        Assert.Equal(50u, firedEvents[0].EmoteId);
        Assert.Equal("Ysaline", firedEvents[0].Sender);
        normalizer.Received(1).Normalize("Ysaline");

        // Tick 3: player continues looping emote 50 -> no duplicate event, no extra normalization
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        Assert.Single(firedEvents);
        normalizer.Received(1).Normalize("Ysaline");

        // Tick 4: player stops emote (0) -> state cleared without firing an event
        activeEmoteId = 0;
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        Assert.Single(firedEvents);

        // Tick 5: player performs emote 50 again -> fires a second time
        activeEmoteId = 50;
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        Assert.Equal(2, firedEvents.Count);
    }

    [Fact]
    public void OnFrameworkUpdate_AppendsCrossWorldServerAndPrunesDespawnedEntities() {
        var objectTable = Substitute.For<IObjectTable>();
        var framework = Substitute.For<IFramework>();
        var normalizer = Substitute.For<IPlayerNameNormalizer>();
        var dataManager = Substitute.For<IDataManager>();

        normalizer.Normalize(Arg.Any<string>()).Returns(ci => ci.Arg<string>());

        var localPlayer = Substitute.For<IPlayerCharacter>();
        localPlayer.GameObjectId.Returns(1UL);
        localPlayer.Name.Returns(new SeString(new TextPayload("Local Host")));
        objectTable.LocalPlayer.Returns(localPlayer);

        var guestPlayer = Substitute.For<IPlayerCharacter>();
        guestPlayer.GameObjectId.Returns(2UL);
        guestPlayer.Name.Returns(new SeString(new TextPayload("Dou King")));

        var players = new List<IGameObject> { localPlayer, guestPlayer };
        objectTable.GetEnumerator().Returns(ci => players.GetEnumerator());

        using var watcher = new EmoteWatcher(
            objectTable,
            framework,
            normalizer,
            dataManager,
            chara => chara.GameObjectId == 2UL ? 55u : 0u,
            chara => chara.GameObjectId == 2UL ? 56u : 73u,
            worldId => worldId == 56u ? "Phoenix" : "Moogle");

        watcher.RestrictToParticipants = false;
        watcher.Start();

        var firedEvents = new List<EmoteGameEvent>();
        watcher.EventFired += e => firedEvents.Add((EmoteGameEvent)e);

        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        Assert.Single(firedEvents);
        Assert.Equal("Dou King@Phoenix", firedEvents[0].Sender);

        // Use ReferenceEquals because IGameObject implements IEquatable<IGameObject>, which returns false on unconfigured mocks
        players.RemoveAll(p => ReferenceEquals(p, guestPlayer));
        Assert.Single(players);

        for (int i = 0; i < 300; i++)
            framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);

        // Guest returns still performing emote 55 -> fires again because stale state was pruned
        players.Add(guestPlayer);
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        Assert.Equal(2, firedEvents.Count);
    }

    [Fact]
    public void OnFrameworkUpdate_SkipsScanningDuringAreaTransitions() {
        var objectTable = Substitute.For<IObjectTable>();
        var framework = Substitute.For<IFramework>();
        var normalizer = Substitute.For<IPlayerNameNormalizer>();
        var dataManager = Substitute.For<IDataManager>();
        var condition = Substitute.For<ICondition>();

        normalizer.Normalize(Arg.Any<string>()).Returns(ci => ci.Arg<string>());
        condition[ConditionFlag.BetweenAreas].Returns(true);

        var localPlayer = Substitute.For<IPlayerCharacter>();
        localPlayer.GameObjectId.Returns(100UL);
        localPlayer.Name.Returns(new SeString(new TextPayload("Ysaline")));
        objectTable.LocalPlayer.Returns(localPlayer);

        var players = new List<IGameObject> { localPlayer };
        objectTable.GetEnumerator().Returns(ci => players.GetEnumerator());

        using var watcher = new EmoteWatcher(
            objectTable,
            framework,
            normalizer,
            dataManager,
            chara => 50u,
            chara => 73u,
            worldId => "Moogle",
            condition);

        watcher.RestrictToParticipants = false;
        watcher.Start();

        var firedEvents = new List<EmoteGameEvent>();
        watcher.EventFired += e => firedEvents.Add((EmoteGameEvent)e);

        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        Assert.Empty(firedEvents);

        condition[ConditionFlag.BetweenAreas].Returns(false);
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        Assert.Single(firedEvents);
    }
}