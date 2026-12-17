namespace RolePlayer.Core.GameEngine.Services;

using Dalamud.Plugin.Services;
using RolePlayer.API.Interop.Contracts;
using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using RolePlayer.Core.Logging.Contracts;
using System;
using System.Collections.Concurrent;

public class ChatBroadcaster : IChatBroadcaster, IDisposable {
    private INativeExecutionService nativeExecution;
    private IChatGui chatGui;
    private ILoggerService logger;
    private IFramework framework;
    private ISystemMessageTracker systemMessageTracker;

    private ConcurrentQueue<(string Message, GameChatChannel Channel)> messageQueue = new();
    private DateTime lastBroadcastTime = DateTime.MinValue;
    private readonly TimeSpan broadcastDelay = TimeSpan.FromSeconds(1.5);

    public ChatBroadcaster(
        INativeExecutionService nativeExecution,
        IChatGui chatGui,
        ILoggerService logger,
        IFramework framework,
        ISystemMessageTracker systemMessageTracker) {

        this.nativeExecution = nativeExecution;
        this.chatGui = chatGui;
        this.logger = logger;
        this.framework = framework;
        this.systemMessageTracker = systemMessageTracker;

        this.framework.Update += this.OnFrameworkUpdate;
    }

    public void Broadcast(string message, GameChatChannel channel) {
        if (string.IsNullOrWhiteSpace(message)) return;

        bool wasEmpty = this.messageQueue.IsEmpty;

        var formattedMessage = message.Replace("\\n", "\n");
        var lines = formattedMessage.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.RemoveEmptyEntries);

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

        if (wasEmpty) this.lastBroadcastTime = DateTime.Now;
    }

    private static bool IsNativeDiceSlashCommand(string commandLine) {
        return commandLine.Equals("/random", StringComparison.OrdinalIgnoreCase) ||
               commandLine.StartsWith("/random ", StringComparison.OrdinalIgnoreCase) ||
               commandLine.Equals("/dice", StringComparison.OrdinalIgnoreCase) ||
               commandLine.StartsWith("/dice ", StringComparison.OrdinalIgnoreCase);
    }

    private void OnFrameworkUpdate(IFramework fw) {
        if (this.messageQueue.IsEmpty) return;

        if (DateTime.Now - this.lastBroadcastTime >= this.broadcastDelay) {
            if (this.messageQueue.TryDequeue(out var payload)) {
                this.ExecuteBroadcast(payload.Message, payload.Channel);
                this.lastBroadcastTime = DateTime.Now;
            }
        }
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
        this.framework.Update -= this.OnFrameworkUpdate;
    }
}