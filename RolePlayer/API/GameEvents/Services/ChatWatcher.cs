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

public partial class ChatWatcher : IGameEventWatcher {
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

    [GeneratedRegex(@"(lancer d(?:e|'un) dé(?:\s+\d+)?\s*!|\(1-\d+\)\s*\d+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CustomDiceCommandRegex();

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
            if (payload is TextPayload tp) sb.Append(tp.Text);
            else if (payload is IconPayload) sb.Append('@');
        }

        return sb.ToString();
    }

    private bool IsFallbackDiceRoll(string messageText) {
        if (CustomDiceCommandRegex().IsMatch(messageText)) return true;

        if (this.dynamicDicePatterns == null || this.dynamicDicePatterns.Count == 0) {
            return messageText.Contains("you roll", StringComparison.OrdinalIgnoreCase) ||
                   messageText.Contains("obtenez", StringComparison.OrdinalIgnoreCase) ||
                   messageText.Contains("würfelst", StringComparison.OrdinalIgnoreCase);
        }

        return this.dynamicDicePatterns.Any(regex => regex.IsMatch(messageText));
    }

    private static bool IsLocalPlayerRoll(string messageText) {
        return messageText.Contains("you roll", StringComparison.OrdinalIgnoreCase) ||
               messageText.Contains("vous obtenez", StringComparison.OrdinalIgnoreCase) ||
               messageText.Contains("vous jetez", StringComparison.OrdinalIgnoreCase) ||
               messageText.Contains("du würfelst", StringComparison.OrdinalIgnoreCase);
    }

    private void OnChatMessage(IChatMessage message) {
        if (message.Message == null) return;

        string messageText = message.Message.TextValue;

        if (this.systemMessageTracker.IsSystemMessage(messageText)) return;

        bool isDiceRollLogKind = false;

        try {
            int logKind = (int)message.LogKind;
            isDiceRollLogKind = logKind == 73 || logKind == 74 || logKind == 2122 || logKind == 2123;
        }
        catch { }

        bool hasIconPayload = message.Message.Payloads.Any(p => p is IconPayload);

        if (isDiceRollLogKind || (hasIconPayload && this.IsFallbackDiceRoll(messageText))) {
            this.HandleDiceRoll(message, messageText);
            return;
        }

        var channel = message.LogKind.ToGameChatChannel();

        if (channel.HasValue) {
            string senderName = this.nameNormalizer.Normalize(this.ExtractTextWithCrossWorld(message.Sender));
            if (string.IsNullOrEmpty(senderName)) return;

            if (this.RestrictToParticipants && !this.participants.Contains(senderName)) return;

            string localName = this.objectTable.LocalPlayer?.Name != null
                ? this.nameNormalizer.Normalize(this.objectTable.LocalPlayer.Name.TextValue)
                : string.Empty;
            bool isLocalPlayer = !string.IsNullOrEmpty(localName) &&
                                 senderName.Equals(localName, StringComparison.OrdinalIgnoreCase);

            this.EventFired?.Invoke(new ChatGameEvent {
                Sender = senderName,
                Message = messageText,
                Channel = channel.Value,
                IsLocalPlayer = isLocalPlayer
            });
        }
    }

    private void HandleDiceRoll(IChatMessage message, string messageText) {
        this.logger.Debug($"[ChatWatcher] Handling dice roll string: '{messageText}'");

        if (!this.diceParser.TryParse(messageText, out int roll, out int maxRoll)) {
            this.logger.Warning($"[ChatWatcher] Failed to parse dice roll message: '{messageText}'");
            return;
        }

        string localName = this.objectTable.LocalPlayer?.Name != null
            ? this.nameNormalizer.Normalize(this.objectTable.LocalPlayer.Name.TextValue)
            : string.Empty;

        string sender = this.nameNormalizer.Normalize(this.ExtractTextWithCrossWorld(message.Sender));
        bool isLocalRollText = IsLocalPlayerRoll(messageText);

        if (string.IsNullOrEmpty(sender)) {
            var playerPayload = message.Message.Payloads.OfType<PlayerPayload>().FirstOrDefault();
            if (playerPayload != null) sender = this.nameNormalizer.Normalize(playerPayload.PlayerName);
        }

        if (string.IsNullOrEmpty(sender) && isLocalRollText && !string.IsNullOrEmpty(localName))
            sender = localName;

        if (string.IsNullOrEmpty(sender) || (!isLocalRollText && !this.participants.Contains(sender))) {
            string normalizedMessageText = this.ExtractTextWithCrossWorld(message.Message);
            var matchedParticipant = this.participants.FirstOrDefault(p => normalizedMessageText.Contains(p, StringComparison.OrdinalIgnoreCase));
            if (matchedParticipant != null) sender = matchedParticipant;
        }

        if (string.IsNullOrEmpty(sender)) {
            this.logger.Warning("[ChatWatcher] Failed to resolve a sender for the dice roll.");
            return;
        }

        bool isLocalPlayer = isLocalRollText ||
                             (!string.IsNullOrEmpty(localName) && sender.Equals(localName, StringComparison.OrdinalIgnoreCase));

        this.logger.Info($"[ChatWatcher] Firing DiceRollGameEvent -> Sender: {sender}, Roll: {roll}, MaxRoll: {maxRoll}, IsHost: {isLocalPlayer}");
        this.EventFired?.Invoke(new DiceRollGameEvent {
            Sender = sender,
            Roll = roll,
            MaxRoll = maxRoll,
            IsLocalPlayer = isLocalPlayer
        });
    }

    public void Dispose() {
        this.Stop();
    }
}