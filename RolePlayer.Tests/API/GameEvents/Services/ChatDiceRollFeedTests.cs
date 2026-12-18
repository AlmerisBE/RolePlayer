namespace RolePlayer.Tests.API.GameEvents.Services;

using Dalamud.Game.Chat;
using Dalamud.Game.ClientState.Conditions;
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
    public void ProcessMessage_EmitsVerifiedDiceRollsAndRejectsLoginSystemNotices() {
        var chatGui = Substitute.For<IChatGui>();
        var objectTable = Substitute.For<IObjectTable>();
        var clientState = Substitute.For<IClientState>();
        var condition = Substitute.For<ICondition>();
        var diceParser = new DiceRollParser();
        var normalizer = new PlayerNameNormalizer();
        var patternProvider = Substitute.For<IDicePatternProvider>();
        var systemTracker = Substitute.For<ISystemMessageTracker>();

        clientState.IsLoggedIn.Returns(true);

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
            _ => 73u,
            clientState,
            condition);

        var observed = new List<DiceRollObservation>();
        feed.DiceRolled += obs => observed.Add(obs);

        // 1. Novice Network login system packet (XivChatType.NoviceNetworkSystem = 75) with two numbers must be ignored
        var nnLoginMsg = Substitute.For<IChatMessage>();
        nnLoginMsg.LogKind.Returns(XivChatType.NoviceNetworkSystem);
        nnLoginMsg.Sender.Returns(new SeString());
        nnLoginMsg.Message.Returns(new SeString(new TextPayload("Vous avez rejoint le Réseau des novices. Actuellement : 85 mentors et 210 novices.")));
        feed.ProcessMessage(nnLoginMsg);
        Assert.Empty(observed);

        // 2. Target marker message (XivChatType.Sign = 73) must be ignored
        var signMsg = Substitute.For<IChatMessage>();
        signMsg.LogKind.Returns(XivChatType.Sign);
        signMsg.Sender.Returns(new SeString());
        signMsg.Message.Returns(new SeString(new TextPayload("Marqueur Cible 1 attribué (groupe 2).")));
        feed.ProcessMessage(signMsg);
        Assert.Empty(observed);

        // 3. Non-dice message containing non-dice IconPayload and French "obtenez" must be ignored
        var rewardMsg = Substitute.For<IChatMessage>();
        rewardMsg.LogKind.Returns(XivChatType.FreeCompany);
        rewardMsg.Sender.Returns(new SeString());
        rewardMsg.Message.Returns(new SeString(
            new IconPayload(BitmapFontIcon.CrossWorld),
            new TextPayload("Vous obtenez 150 points (bonus 300) !")));
        feed.ProcessMessage(rewardMsg);
        Assert.Empty(observed);

        // 4. Regular /say chat mentioning dice numbers must be ignored
        var sayMsg = Substitute.For<IChatMessage>();
        sayMsg.LogKind.Returns(XivChatType.Say);
        sayMsg.Sender.Returns(new SeString(new TextPayload("Someone")));
        sayMsg.Message.Returns(new SeString(new TextPayload("Random! You roll a 50 (out of 100)")));
        feed.ProcessMessage(sayMsg);
        Assert.Empty(observed);

        // 5. Messages arriving during login zone transition (BetweenAreas) must be ignored
        condition[ConditionFlag.BetweenAreas].Returns(true);
        var transitionRoll = Substitute.For<IChatMessage>();
        transitionRoll.LogKind.Returns(XivChatType.RandomNumber);
        transitionRoll.Sender.Returns(new SeString(new TextPayload("Bystander")));
        transitionRoll.Message.Returns(new SeString(new TextPayload("Random! Bystander rolls a 400 (out of 999).")));
        feed.ProcessMessage(transitionRoll);
        Assert.Empty(observed);
        condition[ConditionFlag.BetweenAreas].Returns(false);

        // 6. Local player French /random 542 roll on XivChatType.RandomNumber (74)
        var localRollMsg = Substitute.For<IChatMessage>();
        localRollMsg.LogKind.Returns(XivChatType.RandomNumber);
        localRollMsg.Sender.Returns(new SeString());
        localRollMsg.Message.Returns(new SeString(new TextPayload("Lancer d'un dé 542 ! Vous obtenez un 128 !")));
        feed.ProcessMessage(localRollMsg);

        Assert.Single(observed);
        Assert.True(observed[0].IsLocalPlayer);
        Assert.Equal("Local Hero", observed[0].SenderName);
        Assert.Equal(128, observed[0].Roll);
        Assert.Equal(542, observed[0].MaxRoll);

        // 7. Remote player roll on filter-masked RandomNumber log kind 2122 (2048 | 74)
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

        // 8. Party /dice roll containing BitmapFontIcon.Dice payload is accepted
        var partyDiceMsg = Substitute.For<IChatMessage>();
        partyDiceMsg.LogKind.Returns(XivChatType.Party);
        partyDiceMsg.Sender.Returns(new SeString(new TextPayload("Party Friend")));
        partyDiceMsg.Message.Returns(new SeString(
            new IconPayload(BitmapFontIcon.Dice),
            new TextPayload("Random! (1-14) 7")));
        feed.ProcessMessage(partyDiceMsg);

        Assert.Equal(3, observed.Count);
        Assert.Equal("Party Friend", observed[2].SenderName);
        Assert.Equal(7, observed[2].Roll);
        Assert.Equal(14, observed[2].MaxRoll);
    }
}