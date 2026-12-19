namespace RolePlayer.Tests.Core.GameEngine.Services;

using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Plugin.Services;
using NSubstitute;
using RolePlayer.API.Interop.Contracts;
using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using RolePlayer.Core.GameEngine.Services;
using RolePlayer.Core.Logging.Contracts;
using System;
using System.Collections.Generic;
using System.Reflection;
using Xunit;

public class ChatBroadcasterStabilityTests {
    [Fact]
    public void OnFrameworkUpdate_PausesDuringZoneTransitionsAndClearQueueDropsPendingCommands() {
        var nativeExec = Substitute.For<INativeExecutionService>();
        var chatGui = Substitute.For<IChatGui>();
        var logger = Substitute.For<ILoggerService>();
        var framework = Substitute.For<IFramework>();
        var tracker = new SystemMessageTracker();
        var objectTable = Substitute.For<IObjectTable>();
        var clientState = Substitute.For<IClientState>();
        var condition = Substitute.For<ICondition>();

        var player = Substitute.For<IPlayerCharacter>();
        objectTable.LocalPlayer.Returns(player);
        clientState.IsLoggedIn.Returns(true);

        DateTime fakeNowUtc = new DateTime(2026, 12, 19, 2, 0, 0, DateTimeKind.Utc);
        using var broadcaster = new ChatBroadcaster(
            nativeExec,
            chatGui,
            logger,
            framework,
            tracker,
            objectTable,
            clientState,
            condition,
            () => fakeNowUtc);

        broadcaster.Broadcast("First line\nSecond line", GameChatChannel.Say);

        // Advance clock past 1.5s while player is in a loading screen -> must NOT execute native macro
        fakeNowUtc = fakeNowUtc.AddSeconds(2);
        condition[ConditionFlag.BetweenAreas].Returns(true);
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        nativeExec.DidNotReceiveWithAnyArgs().Execute(default!);

        // Loading finishes -> first message executes
        condition[ConditionFlag.BetweenAreas].Returns(false);
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        nativeExec.Received(1).Execute("/s First line");

        // ClearQueue drops remaining queued line
        broadcaster.ClearQueue();
        fakeNowUtc = fakeNowUtc.AddSeconds(2);
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        nativeExec.DidNotReceive().Execute("/s Second line");
    }

    [Fact]
    public void LastBroadcastTimeReflection_HandlesLocalDateTimeRewindAcrossTimezones() {
        var nativeExec = Substitute.For<INativeExecutionService>();
        var chatGui = Substitute.For<IChatGui>();
        var logger = Substitute.For<ILoggerService>();
        var framework = Substitute.For<IFramework>();
        var tracker = new SystemMessageTracker();

        using var broadcaster = new ChatBroadcaster(nativeExec, chatGui, logger, framework, tracker);
        broadcaster.Broadcast("Reflected line", GameChatChannel.Say);

        var timeField = typeof(ChatBroadcaster).GetField("lastBroadcastTime", BindingFlags.NonPublic | BindingFlags.Instance);
        Assert.NotNull(timeField);
        timeField!.SetValue(broadcaster, DateTime.Now.AddSeconds(-2));

        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        nativeExec.Received(1).Execute("/s Reflected line");
    }

    [Fact]
    public void StopSession_ClearsBroadcasterQueueImmediately() {
        var logger = Substitute.For<ILoggerService>();
        var factory = Substitute.For<IGameEngineFactory>();
        var engine = Substitute.For<IGameEngine>();
        var broadcaster = Substitute.For<IChatBroadcaster>();

        factory.CreateEngine("StateMachineEngine").Returns(engine);

        using var sessionService = new GameSessionService(logger, factory, Array.Empty<IGameEventWatcher>(), broadcaster);

        var config = new GameSessionConfig {
            Game = new GameDefinition {
                Name = "Slots",
                Stages = new List<GameStage> { new GameStage { Id = "s1", Name = "S1" } }
            },
            ListeningChannels = new HashSet<GameChatChannel> { GameChatChannel.Say }
        };

        Assert.True(sessionService.StartSession(config));
        sessionService.StopSession();

        broadcaster.Received(1).ClearQueue();
    }
}