namespace RolePlayer.Tests.API.GameEvents.Services;

using Dalamud.Game.Chat;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Plugin.Services;
using NSubstitute;
using RolePlayer.API.GameEvents.Contracts;
using RolePlayer.API.GameEvents.Services;
using RolePlayer.Core.DeathRoll.Models;
using RolePlayer.Core.GameEngine.Contracts;
using System.Collections.Generic;
using Xunit;

public class ChatDiceRollFeedTests {
    [Fact]
    public void ProcessMessage_EmitsLocalAndRemoteRollsAndIgnoresNormalChat() {
        var chatGui = Substitute.For<IChatGui>();
        var objectTable = Substitute.For<IObjectTable>();
        var diceParser = new DiceRollParser();
        var normalizer = new PlayerNameNormalizer();
        var patternProvider = Substitute.For<IDicePatternProvider>();
        var systemTracker = Substitute.For<ISystemMessageTracker>();

        var localPlayer = Substitute.For<IPlayerCharacter>();
        localPlayer.Name.Returns(new SeString(new TextPayload("Local Hero")));
        objectTable.LocalPlayer.Returns(localPlayer);

        using var feed = new ChatDiceRollFeed(
            chatGui,
            objectTable,
            diceParser,
            normalizer,
            patternProvider,
            systemTracker,
            _ => 73u);

        var observed = new List<DiceRollObservation>();
        feed.DiceRolled += obs => observed.Add(obs);

        // Regular /say chat mentioning numbers must be ignored
        var sayMsg = Substitute.For<IChatMessage>();
        sayMsg.LogKind.Returns(XivChatType.Say);
        sayMsg.Sender.Returns(new SeString(new TextPayload("Someone")));
        sayMsg.Message.Returns(new SeString(new TextPayload("You roll a 50 (out of 100)")));
        feed.ProcessMessage(sayMsg);
        Assert.Empty(observed);

        // Local player French /random 542 roll on log kind 73
        var localRollMsg = Substitute.For<IChatMessage>();
        localRollMsg.LogKind.Returns((XivChatType)73);
        localRollMsg.Sender.Returns(new SeString());
        localRollMsg.Message.Returns(new SeString(new TextPayload("Vous jetez les dés (542) et obtenez 128 !")));
        feed.ProcessMessage(localRollMsg);

        Assert.Single(observed);
        Assert.True(observed[0].IsLocalPlayer);
        Assert.Equal("Local Hero", observed[0].SenderName);
        Assert.Equal(128, observed[0].Roll);
        Assert.Equal(542, observed[0].MaxRoll);

        // Remote player roll on filter-masked log kind 2122 (2048 | 74)
        var remoteRollMsg = Substitute.For<IChatMessage>();
        remoteRollMsg.LogKind.Returns((XivChatType)2122);
        remoteRollMsg.Sender.Returns(new SeString(new TextPayload("Jane Doe")));
        remoteRollMsg.Message.Returns(new SeString(new TextPayload("Random! Jane Doe rolls a 14 (out of 128).")));
        feed.ProcessMessage(remoteRollMsg);

        Assert.Equal(2, observed.Count);
        Assert.False(observed[1].IsLocalPlayer);
        Assert.Equal("Jane Doe", observed[1].SenderName);
        Assert.Equal(14, observed[1].Roll);
        Assert.Equal(128, observed[1].MaxRoll);
    }
}