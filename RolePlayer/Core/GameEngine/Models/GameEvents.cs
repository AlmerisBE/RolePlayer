namespace RolePlayer.Core.GameEngine.Models;

using System;
using System.Collections.Generic;

public abstract class GameEvent {
    public string Sender { get; init; } = string.Empty;
}

public class ChatGameEvent : GameEvent {
    private string message = string.Empty;

    public string Message {
        get => this.message;
        init {
            this.message = value ?? string.Empty;
            this.ParseTokens(this.message);
        }
    }

    public GameChatChannel Channel { get; init; }
    public bool IsLocalPlayer { get; init; }
    public string Command { get; private set; } = string.Empty;
    public string RawArguments { get; private set; } = string.Empty;
    public IReadOnlyList<string> Arguments { get; private set; } = Array.Empty<string>();

    public string GetArgument(int oneBasedIndex) {
        if (oneBasedIndex < 1 || oneBasedIndex > this.Arguments.Count) return string.Empty;
        return this.Arguments[oneBasedIndex - 1];
    }

    private void ParseTokens(string rawMessage) {
        if (string.IsNullOrWhiteSpace(rawMessage)) {
            this.Command = string.Empty;
            this.RawArguments = string.Empty;
            this.Arguments = Array.Empty<string>();
            return;
        }

        string trimmed = rawMessage.Trim();
        string[] parts = trimmed.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return;

        this.Command = parts[0];

        if (parts.Length == 1) {
            this.RawArguments = string.Empty;
            this.Arguments = Array.Empty<string>();
            return;
        }

        int firstSpace = trimmed.IndexOf(' ');
        this.RawArguments = firstSpace >= 0 ? trimmed.Substring(firstSpace + 1).Trim() : string.Empty;

        var args = new string[parts.Length - 1];
        Array.Copy(parts, 1, args, 0, args.Length);
        this.Arguments = args;
    }
}

public class EmoteGameEvent : GameEvent {
    public uint EmoteId { get; init; }
}