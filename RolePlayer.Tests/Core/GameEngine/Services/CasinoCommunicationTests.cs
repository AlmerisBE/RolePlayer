namespace RolePlayer.Tests.Core.GameEngine.Services;

using Dalamud.Game.Chat;
using Dalamud.Game.Text;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Plugin.Services;
using NSubstitute;
using RolePlayer.API.GameEvents.Extensions;
using RolePlayer.API.Interop.Contracts;
using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using RolePlayer.Core.GameEngine.Services;
using RolePlayer.Core.GameEngine.Services.Handlers;
using RolePlayer.Core.Logging.Contracts;
using System;
using System.Collections.Generic;
using Xunit;

public class CasinoCommunicationTests {
    [Fact]
    public void XivChatTypeExtensions_MapsTellIncomingToGameChatChannelTell() {
        Assert.Equal(GameChatChannel.Tell, XivChatType.TellIncoming.ToGameChatChannel());
    }

    [Fact]
    public void ChatBroadcaster_SendTell_FormatsCrossWorldCommandAndRespectsThrottling() {
        var nativeExec = Substitute.For<INativeExecutionService>();
        var chatGui = Substitute.For<IChatGui>();
        var logger = Substitute.For<ILoggerService>();
        var framework = Substitute.For<IFramework>();
        var tracker = Substitute.For<ISystemMessageTracker>();

        DateTime now = new(2026, 12, 27, 12, 0, 0, DateTimeKind.Utc);
        using var broadcaster = new ChatBroadcaster(
            nativeExec, chatGui, logger, framework, tracker,
            null, null, null, () => now);

        broadcaster.SendTell("Ysaline Sylv'anir@Phoenix", "Votre mise de 10,000g est enregistrée.", GameChatChannel.Say);

        // Before 1.5s throttle delay: not executed yet
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        nativeExec.DidNotReceive().Execute(Arg.Any<string>());

        // After 2s: executed with exact /tell Name@World command
        now = now.AddSeconds(2);
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);

        nativeExec.Received(1).Execute("/tell Ysaline Sylv'anir@Phoenix Votre mise de 10,000g est enregistrée.");
    }

    [Fact]
    public void ChatBroadcaster_WhenTellRecipientIsBusy_ReportsFailureAndFallsBackWhenEnabled() {
        var nativeExec = Substitute.For<INativeExecutionService>();
        var chatGui = Substitute.For<IChatGui>();
        var logger = Substitute.For<ILoggerService>();
        var framework = Substitute.For<IFramework>();
        var tracker = Substitute.For<ISystemMessageTracker>();

        DateTime now = new(2026, 12, 27, 12, 0, 0, DateTimeKind.Utc);
        using var broadcaster = new ChatBroadcaster(
            nativeExec, chatGui, logger, framework, tracker,
            null, null, null, () => now);
        broadcaster.FallbackToPublicOnTellFailure = true;

        string? failedPlayer = null;
        broadcaster.TellDeliveryFailed += (player, _) => failedPlayer = player;

        broadcaster.SendTell("Busy Player@Moogle", "Solde : +10,000g", GameChatChannel.Say);
        now = now.AddSeconds(2);
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);

        var errMsg = Substitute.For<IChatMessage>();
        errMsg.LogKind.Returns(XivChatType.ErrorMessage);
        errMsg.Message.Returns(new SeString(new TextPayload("Busy Player is currently busy and cannot receive tells.")));
        var onChatMessage = typeof(ChatBroadcaster).GetMethod("OnChatMessage", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        onChatMessage!.Invoke(broadcaster, new object[] { errMsg });

        Assert.Equal("Busy Player@Moogle", failedPlayer);

        now = now.AddSeconds(2);
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);

        nativeExec.Received(1).Execute("/s [Busy Player@Moogle] Solde : +10,000g");
    }

    [Fact]
    public void BroadcastMessageAndPlaceBet_HonorOptionalAudienceParameterWithPublicDefault() {
        var parser = new BetAmountParser();
        var handlers = new List<IGameActionHandler> {
            new BroadcastMessageHandler(),
            new PlaceBetHandler(parser)
        };
        var exec = new GameActionExecutionService(handlers);

        var targeted = new List<GameBroadcastRequest>();
        exec.TargetedBroadcastRequested += req => targeted.Add(req);

        var context = new GameSessionContext {
            CurrentEvent = new ChatGameEvent {
                Sender = "Alice@Phoenix",
                Channel = GameChatChannel.Tell,
                Message = "!bet 25k"
            }
        };

        // Default Audience -> Public
        exec.Execute(new GameActionConfig {
            ActionType = "BroadcastMessage",
            Parameters = new Dictionary<string, string> { { "Message", "Public notice" } }
        }, context);

        // Explicit PrivateToSender on PlaceBet
        exec.Execute(new GameActionConfig {
            ActionType = "PlaceBet",
            Parameters = new Dictionary<string, string> {
                { "RequireTarget", "false" },
                { "Audience", "PrivateToSender" },
                { "ConfirmMessage", "Confirmed {Bet.Amount}g" }
            }
        }, context);

        // Explicit ReplyToSource on BroadcastMessage
        exec.Execute(new GameActionConfig {
            ActionType = "BroadcastMessage",
            Parameters = new Dictionary<string, string> {
                { "Audience", "ReplyToSource" },
                { "Message", "Reply message" }
            }
        }, context);

        Assert.Equal(3, targeted.Count);
        Assert.Equal(MessageAudience.Public, targeted[0].Audience);
        Assert.Equal(MessageAudience.PrivateToSender, targeted[1].Audience);
        Assert.Equal("Alice@Phoenix", targeted[1].TargetPlayer);
        Assert.Equal(MessageAudience.ReplyToSource, targeted[2].Audience);
        Assert.Equal(GameChatChannel.Tell, targeted[2].SourceChannel);
    }
}
