namespace RolePlayer.Core.GameEngine.Services;

using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using Microsoft.Extensions.DependencyInjection;
using RolePlayer.API.Interop.Contracts;
using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using RolePlayer.Core.Logging.Contracts;
using System;
using System.Collections.Concurrent;

public class ChatBroadcaster : IChatBroadcaster, IDisposable {
    private static readonly string[] LineSeparators = { "\r\n", "\r", "\n" };

    private INativeExecutionService nativeExecution;
    private IChatGui chatGui;
    private ILoggerService logger;
    private IFramework framework;
    private ISystemMessageTracker systemMessageTracker;
    private IObjectTable? objectTable;
    private IClientState? clientState;
    private ICondition? condition;
    private Func<DateTime> utcNowProvider;

    private ConcurrentQueue<(string Message, GameChatChannel Channel)> messageQueue = new();
    private DateTime lastBroadcastTime = DateTime.MinValue;
    private readonly TimeSpan broadcastDelay = TimeSpan.FromSeconds(1.5);
    private bool isDisposed = false;

    [ActivatorUtilitiesConstructor]
    public ChatBroadcaster(
        INativeExecutionService nativeExecution,
        IChatGui chatGui,
        ILoggerService logger,
        IFramework framework,
        ISystemMessageTracker systemMessageTracker,
        IObjectTable objectTable,
        IClientState clientState,
        ICondition condition)
        : this(nativeExecution, chatGui, logger, framework, systemMessageTracker, objectTable, clientState, condition, null) { }

    public ChatBroadcaster(
        INativeExecutionService nativeExecution,
        IChatGui chatGui,
        ILoggerService logger,
        IFramework framework,
        ISystemMessageTracker systemMessageTracker)
        : this(nativeExecution, chatGui, logger, framework, systemMessageTracker, null, null, null, null) { }

    public ChatBroadcaster(
        INativeExecutionService nativeExecution,
        IChatGui chatGui,
        ILoggerService logger,
        IFramework framework,
        ISystemMessageTracker systemMessageTracker,
        IObjectTable? objectTable,
        IClientState? clientState,
        ICondition? condition,
        Func<DateTime>? utcNowProvider) {

        this.nativeExecution = nativeExecution;
        this.chatGui = chatGui;
        this.logger = logger;
        this.framework = framework;
        this.systemMessageTracker = systemMessageTracker;
        this.objectTable = objectTable;
        this.clientState = clientState;
        this.condition = condition;
        this.utcNowProvider = utcNowProvider ?? (() => DateTime.UtcNow);

        this.framework.Update += this.OnFrameworkUpdate;
    }

    public void Broadcast(string message, GameChatChannel channel) {
        if (this.isDisposed || string.IsNullOrWhiteSpace(message)) return;

        bool wasEmpty = this.messageQueue.IsEmpty;

        var formattedMessage = message.Replace("\\n", "\n");
        var lines = formattedMessage.Split(LineSeparators, StringSplitOptions.RemoveEmptyEntries);

        foreach (var line in lines) {
            var trimmed = line.Trim();
            if (string.IsNullOrWhiteSpace(trimmed)) continue;
            if (trimmed.StartsWith("<wait", StringComparison.OrdinalIgnoreCase)) continue;

            if (!IsNativeDiceSlashCommand(trimmed)) {
                string trackableText = trimmed;
                if (trimmed.StartsWith("/")) {
                    int firstSpace = trimmed.IndexOf(' ');
                    if (firstSpace != -1 && firstSpace < trimmed.Length - 1)
                        trackableText = trimmed.Substring(firstSpace + 1).Trim();
                }

                this.systemMessageTracker.TrackMessage(trackableText);
            }

            this.messageQueue.Enqueue((trimmed, channel));
        }

        if (wasEmpty) this.lastBroadcastTime = this.utcNowProvider();
    }

    public void ClearQueue() {
        while (this.messageQueue.TryDequeue(out _)) { }
    }

    private static bool IsNativeDiceSlashCommand(string commandLine) {
        return commandLine.Equals("/random", StringComparison.OrdinalIgnoreCase) ||
               commandLine.StartsWith("/random ", StringComparison.OrdinalIgnoreCase) ||
               commandLine.Equals("/dice", StringComparison.OrdinalIgnoreCase) ||
               commandLine.StartsWith("/dice ", StringComparison.OrdinalIgnoreCase);
    }

    private void OnFrameworkUpdate(IFramework fw) {
        if (this.isDisposed || this.messageQueue.IsEmpty) return;
        if (!this.CanBroadcastSafely()) return;

        DateTime nowUtc = this.utcNowProvider();
        DateTime lastUtc = this.lastBroadcastTime.Kind == DateTimeKind.Local
            ? this.lastBroadcastTime.ToUniversalTime()
            : this.lastBroadcastTime;

        if (lastUtc != DateTime.MinValue && (nowUtc - lastUtc) < this.broadcastDelay) return;

        if (this.messageQueue.TryDequeue(out var payload)) {
            this.ExecuteBroadcast(payload.Message, payload.Channel);
            this.lastBroadcastTime = this.utcNowProvider();
        }
    }

    private bool CanBroadcastSafely() {
        if (this.clientState != null && !this.clientState.IsLoggedIn) return false;
        if (this.objectTable != null && this.objectTable.LocalPlayer == null) return false;
        if (this.condition == null) return true;

        bool inTransition = this.condition[ConditionFlag.BetweenAreas] ||
                            this.condition[ConditionFlag.BetweenAreas51] ||
                            this.condition[ConditionFlag.LoggingOut];
        return !inTransition;
    }

    private void ExecuteBroadcast(string message, GameChatChannel channel) {
        string channelCmd = channel switch {
            GameChatChannel.Say => "/s",
            GameChatChannel.Yell => "/y",
            GameChatChannel.Shout => "/sh",
            GameChatChannel.Party => "/p",
            GameChatChannel.Alliance => "/a",
            GameChatChannel.FreeCompany => "/fc",
            _ => "/e"
        };

        string finalCommand = message.StartsWith("/") ? message : $"{channelCmd} {message}";

        try {
            this.nativeExecution.Execute(finalCommand);
        }
        catch (Exception ex) {
            this.logger.Error(ex, "[ChatBroadcaster] Native macro execution failed. Falling back to local echo.");
            this.chatGui.Print($"[Bot] {finalCommand}");
        }
    }

    public void Dispose() {
        if (this.isDisposed) return;
        this.isDisposed = true;

        this.framework.Update -= this.OnFrameworkUpdate;
        this.ClearQueue();
    }
}