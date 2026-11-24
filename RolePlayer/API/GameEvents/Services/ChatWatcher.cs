namespace RolePlayer.API.GameEvents.Services;

using Dalamud.Game.Chat;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Plugin.Services;
using RolePlayer.API.GameEvents.Contracts;
using RolePlayer.API.GameEvents.Extensions;
using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using RolePlayer.Core.Logging.Contracts;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

public class ChatWatcher : IGameEventWatcher {
    private IChatGui chatGui;
    private IObjectTable objectTable;
    private ILoggerService logger;
    private IDiceRollParser diceParser;
    private IPlayerNameNormalizer nameNormalizer;
    private IDicePatternProvider dicePatternProvider;
    private ISystemMessageTracker systemMessageTracker;

    private HashSet<string> participants = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<Regex> dynamicDicePatterns;
    private bool isWatching;

    public event Action<GameEvent>? EventFired;
    public bool RestrictToParticipants { get; set; } = true;

    public ChatWatcher(
        IChatGui chatGui,
        IObjectTable objectTable,
        ILoggerService logger,
        IDiceRollParser diceParser,
        IPlayerNameNormalizer nameNormalizer,
        IDicePatternProvider dicePatternProvider,
        ISystemMessageTracker systemMessageTracker) {

        this.chatGui = chatGui;
        this.objectTable = objectTable;
        this.logger = logger;
        this.diceParser = diceParser;
        this.nameNormalizer = nameNormalizer;
        this.dicePatternProvider = dicePatternProvider;
        this.systemMessageTracker = systemMessageTracker;

        this.dynamicDicePatterns = this.dicePatternProvider.GetLocalizedDicePatterns();
    }

    public void Start() {
        if (this.isWatching) return;
        this.chatGui.ChatMessage += this.OnChatMessage;
        this.isWatching = true;
    }

    public void Stop() {
        if (!this.isWatching) return;
        this.chatGui.ChatMessage -= this.OnChatMessage;
        this.isWatching = false;
    }

    public void SetParticipants(IEnumerable<string> participantNames) {
        this.participants = new HashSet<string>(participantNames, StringComparer.OrdinalIgnoreCase);
    }

    public void ClearParticipants() {
        this.participants.Clear();
    }

    private string ExtractTextWithCrossWorld(SeString? seString) {
        if (seString == null || seString.Payloads == null) return string.Empty;

        var sb = new StringBuilder();
        foreach (var payload in seString.Payloads) {
            if (payload is TextPayload tp) {
                sb.Append(tp.Text);
            }
            else if (payload is IconPayload) {
                // By converting any IconPayload to '@', we guarantee the cross-world separator is preserved 
                // before passing the string to the PlayerNameNormalizer.
                sb.Append('@');
            }
        }

        return sb.ToString();
    }

    private static readonly Regex CustomDiceCommandPattern = new(
        @"(lancer d(?:e|'un) dé(?:\s+\d+)?\s*!|\(1-\d+\)\s*\d+)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private bool IsFallbackDiceRoll(string messageText) {
        if (CustomDiceCommandPattern.IsMatch(messageText)) return true;

        if (this.dynamicDicePatterns == null || this.dynamicDicePatterns.Count == 0) {
            string lowerText = messageText.ToLowerInvariant();
            return lowerText.Contains("you roll") || lowerText.Contains("obtenez") || lowerText.Contains("würfelst");
        }

        foreach (var regex in this.dynamicDicePatterns) {
            if (regex.IsMatch(messageText)) return true;
        }

        return false;
    }

    private bool IsLocalPlayerRoll(string textLower) {
        return textLower.Contains("you roll") ||
               textLower.Contains("vous obtenez") ||
               textLower.Contains("vous jetez") ||
               textLower.Contains("du würfelst") ||
               textLower.Contains("を出した");
    }

    private void OnChatMessage(IChatMessage message) {
        if (message.Message == null) return;

        string messageText = message.Message.TextValue;
        string textLower = messageText.ToLowerInvariant();

        // System message self-filtering block
        if (this.systemMessageTracker.IsSystemMessage(messageText)) return;

        if (messageText.TrimStart().StartsWith("[")) return;

        bool isDiceRollLogKind = false;

        try {
            int logKind = (int)message.LogKind;
            isDiceRollLogKind = logKind == 73 || logKind == 74 || logKind == 2122 || logKind == 2123;
        }
        catch { }

        bool hasIconPayload = message.Message.Payloads.Any(p => p is IconPayload);

        if (isDiceRollLogKind || (hasIconPayload && this.IsFallbackDiceRoll(messageText))) {
            this.HandleDiceRoll(message, messageText, textLower);
            return;
        }

        var channel = message.LogKind.ToGameChatChannel();

        if (channel.HasValue) {
            string senderName = this.nameNormalizer.Normalize(this.ExtractTextWithCrossWorld(message.Sender));
            if (string.IsNullOrEmpty(senderName)) return;

            if (this.RestrictToParticipants && !this.participants.Contains(senderName)) return;

            this.EventFired?.Invoke(new ChatGameEvent {
                Sender = senderName,
                Message = messageText,
                Channel = channel.Value
            });
        }
    }

    private void HandleDiceRoll(IChatMessage message, string messageText, string textLower) {
        this.logger.Debug($"[ChatWatcher] Handling dice roll string: '{messageText}'");

        if (this.diceParser.TryParse(messageText, out int roll, out int maxRoll)) {
            string sender = this.nameNormalizer.Normalize(this.ExtractTextWithCrossWorld(message.Sender));

            if (string.IsNullOrEmpty(sender)) {
                foreach (var payload in message.Message.Payloads) {
                    if (payload is PlayerPayload pp) {
                        sender = this.nameNormalizer.Normalize(pp.PlayerName);
                        break;
                    }
                }
            }

            if (string.IsNullOrEmpty(sender) || !this.participants.Contains(sender)) {
                // Reconstruct message text to include @ for icons, ensuring cross-world names can be matched against the participants list.
                string normalizedMessageText = this.ExtractTextWithCrossWorld(message.Message);

                foreach (var p in this.participants) {
                    if (normalizedMessageText.Contains(p, StringComparison.OrdinalIgnoreCase)) {
                        sender = p;
                        break;
                    }
                }
            }

            if (string.IsNullOrEmpty(sender) && this.IsLocalPlayerRoll(textLower)) {
                if (this.objectTable.LocalPlayer != null) {
                    sender = this.nameNormalizer.Normalize(this.objectTable.LocalPlayer.Name.TextValue);
                }
            }

            if (!string.IsNullOrEmpty(sender)) {
                this.logger.Info($"[ChatWatcher] Firing DiceRollGameEvent -> Sender: {sender}, Roll: {roll}, MaxRoll: {maxRoll}");
                this.EventFired?.Invoke(new DiceRollGameEvent {
                    Sender = sender,
                    Roll = roll,
                    MaxRoll = maxRoll
                });
            }
            else {
                this.logger.Warning("[ChatWatcher] Failed to resolve a sender for the dice roll.");
            }
        }
        else {
            this.logger.Warning($"[ChatWatcher] Failed to parse dice roll message: '{messageText}'");
        }
    }

    public void Dispose() {
        this.Stop();
    }
}