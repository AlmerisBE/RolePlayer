namespace RolePlayer.Core.GameEngine.Models;

using System;

public enum MessageAudience {
    Public,
    PrivateToSender,
    ReplyToSource
}

public static class MessageAudienceParser {
    public static MessageAudience Parse(string? rawValue, MessageAudience fallback = MessageAudience.Public) {
        if (string.IsNullOrWhiteSpace(rawValue)) return fallback;

        string trimmed = rawValue.Trim();
        if (Enum.TryParse<MessageAudience>(trimmed, ignoreCase: true, out var parsed)) return parsed;

        return trimmed.ToLowerInvariant() switch {
            "private" or "tell" or "whisper" => MessageAudience.PrivateToSender,
            "reply" or "source" => MessageAudience.ReplyToSource,
            "public" or "broadcast" => MessageAudience.Public,
            _ => fallback
        };
    }
}
