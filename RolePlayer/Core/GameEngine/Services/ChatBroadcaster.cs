namespace RolePlayer.Core.GameEngine.Services;

using Dalamud.Game.Chat;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.Text;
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

    private static readonly string[] TellErrorIndicators = {
        "cannot receive tells",
        "unable to send tell",
        "could not be found",
        "currently busy",
        "is busy",
        "ne peut pas recevoir de murmure",
        "impossible d'envoyer un murmure",
        "est occupé",
        "est actuellement occupé",
        "introuvable",
        "kann derzeit keine flüsternachrichten",
        "beschäftigt",
        "tellを送信できません",
        "ビジー状態"
    };

    private sealed record QueuedBroadcast(
        string Message,
        GameChatChannel Channel,
        string? TargetPlayer = null,
        GameChatChannel? FallbackChannel = null);

    private sealed record PendingTellDelivery(
        string TargetPlayer,
        string OriginalMessage,
        GameChatChannel? FallbackChannel,
        DateTime SentAtUtc);

    private INativeExecutionService nativeExecution;
    private IChatGui chatGui;
    private ILoggerService logger;
    private IFramework framework;
    private ISystemMessageTracker systemMessageTracker;
    private IObjectTable? objectTable;
    private IClientState? clientState;
    private ICondition? condition;
    private Func<DateTime> utcNowProvider;

    private ConcurrentQueue<QueuedBroadcast> messageQueue = new();
    private DateTime lastBroadcastTime = DateTime.MinValue;
    private readonly TimeSpan broadcastDelay = TimeSpan.FromSeconds(1.5);
    private readonly TimeSpan tellErrorWindow = TimeSpan.FromSeconds(5.0);
    private PendingTellDelivery? lastPendingTell;
    private bool isDisposed = false;

    public bool FallbackToPublicOnTellFailure { get; set; } = false;
    public event Action<string, string>? TellDeliveryFailed;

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
        this.chatGui.ChatMessage += this.OnChatMessage;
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

            this.messageQueue.Enqueue(new QueuedBroadcast(trimmed, channel));
        }

        if (wasEmpty) this.lastBroadcastTime = this.utcNowProvider();
    }

    public void SendTell(string targetPlayer, string message, GameChatChannel? fallbackChannel = null) {
        if (this.isDisposed || string.IsNullOrWhiteSpace(message)) return;

        string cleanTarget = targetPlayer?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(cleanTarget)) {
            if (fallbackChannel.HasValue) this.Broadcast(message, fallbackChannel.Value);
            return;
        }

        bool wasEmpty = this.messageQueue.IsEmpty;

        var formattedMessage = message.Replace("\\n", "\n");
        var lines = formattedMessage.Split(LineSeparators, StringSplitOptions.RemoveEmptyEntries);

        foreach (var line in lines) {
            var trimmed = line.Trim();
            if (string.IsNullOrWhiteSpace(trimmed)) continue;
            if (trimmed.StartsWith("<wait", StringComparison.OrdinalIgnoreCase)) continue;

            this.systemMessageTracker.TrackMessage(trimmed);
            this.messageQueue.Enqueue(new QueuedBroadcast(trimmed, GameChatChannel.Tell, cleanTarget, fallbackChannel));
        }

        if (wasEmpty) this.lastBroadcastTime = this.utcNowProvider();
    }

    public void ClearQueue() {
        while (this.messageQueue.TryDequeue(out _)) { }
        this.lastPendingTell = null;
    }

    private static bool IsNativeDiceSlashCommand(string commandLine) {
        return commandLine.Equals("/random", StringComparison.OrdinalIgnoreCase) ||
               commandLine.StartsWith("/random ", StringComparison.OrdinalIgnoreCase) ||
               commandLine.Equals("/dice", StringComparison.OrdinalIgnoreCase) ||
               commandLine.StartsWith("/dice ", StringComparison.OrdinalIgnoreCase);
    }

    private void OnChatMessage(IChatMessage message) {
        if (this.isDisposed || message.Message == null) return;
        if (message.LogKind != XivChatType.ErrorMessage && message.LogKind != XivChatType.SystemError) return;

        var pending = this.lastPendingTell;
        if (pending == null) return;

        DateTime nowUtc = this.utcNowProvider();
        if (nowUtc - pending.SentAtUtc > this.tellErrorWindow) {
            this.lastPendingTell = null;
            return;
        }

        string text = message.Message.TextValue;
        if (!IsTellDeliveryError(text)) return;

        this.lastPendingTell = null;
        this.logger.Warning($"[ChatBroadcaster] Failed to deliver /tell to '{pending.TargetPlayer}': {text}");
        this.TellDeliveryFailed?.Invoke(pending.TargetPlayer, text);

        if (this.FallbackToPublicOnTellFailure && pending.FallbackChannel.HasValue && pending.FallbackChannel.Value != GameChatChannel.Tell) {
            this.Broadcast($"[{pending.TargetPlayer}] {pending.OriginalMessage}", pending.FallbackChannel.Value);
        }
    }

    private static bool IsTellDeliveryError(string text) {
        if (string.IsNullOrWhiteSpace(text)) return false;

        for (int i = 0; i < TellErrorIndicators.Length; i++) {
            if (text.Contains(TellErrorIndicators[i], StringComparison.OrdinalIgnoreCase)) return true;
        }

        return false;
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
            this.ExecuteBroadcast(payload);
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

    private void ExecuteBroadcast(QueuedBroadcast payload) {
        string finalCommand;

        if (payload.Channel == GameChatChannel.Tell && !string.IsNullOrWhiteSpace(payload.TargetPlayer)) {
            finalCommand = $"/tell {payload.TargetPlayer} {payload.Message}";
            this.lastPendingTell = new PendingTellDelivery(
                payload.TargetPlayer,
                payload.Message,
                payload.FallbackChannel,
                this.utcNowProvider());
        }
        else {
            string channelCmd = payload.Channel switch {
                GameChatChannel.Say => "/s",
                GameChatChannel.Yell => "/y",
                GameChatChannel.Shout => "/sh",
                GameChatChannel.Party => "/p",
                GameChatChannel.Alliance => "/a",
                GameChatChannel.FreeCompany => "/fc",
                _ => "/e"
            };

            finalCommand = payload.Message.StartsWith("/") ? payload.Message : $"{channelCmd} {payload.Message}";
        }

        try {
            this.nativeExecution.Execute(finalCommand);
        }
        catch (Exception ex) {
            this.logger.Error(ex, "[ChatBroadcaster] Native macro execution failed. Falling back to local echo.");
            if (payload.Channel == GameChatChannel.Tell && !string.IsNullOrWhiteSpace(payload.TargetPlayer)) {
                this.TellDeliveryFailed?.Invoke(payload.TargetPlayer, ex.Message);
                if (this.FallbackToPublicOnTellFailure && payload.FallbackChannel.HasValue && payload.FallbackChannel.Value != GameChatChannel.Tell) {
                    this.Broadcast($"[{payload.TargetPlayer}] {payload.Message}", payload.FallbackChannel.Value);
                    return;
                }
            }
            this.chatGui.Print($"[Bot] {finalCommand}");
        }
    }

    public void Dispose() {
        if (this.isDisposed) return;
        this.isDisposed = true;

        this.framework.Update -= this.OnFrameworkUpdate;
        this.chatGui.ChatMessage -= this.OnChatMessage;
        this.ClearQueue();
    }
}