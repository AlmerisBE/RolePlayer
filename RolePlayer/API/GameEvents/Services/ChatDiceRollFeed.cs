namespace RolePlayer.API.GameEvents.Services;

using Dalamud.Game.Chat;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using Dalamud.Plugin.Services;
using Microsoft.Extensions.DependencyInjection;
using RolePlayer.API.GameEvents.Contracts;
using RolePlayer.Core.DeathRoll.Contracts;
using RolePlayer.Core.DeathRoll.Models;
using RolePlayer.Core.GameEngine.Contracts;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

public partial class ChatDiceRollFeed : IDiceRollFeed, IDisposable {
    private IChatGui chatGui;
    private IObjectTable objectTable;
    private IDiceRollParser diceParser;
    private IPlayerNameNormalizer nameNormalizer;
    private IDicePatternProvider dicePatternProvider;
    private ISystemMessageTracker systemMessageTracker;
    private Func<IPlayerCharacter, uint> worldIdReader;

    private IReadOnlyList<Regex> dynamicDicePatterns;
    private bool isDisposed = false;

    public event Action<DiceRollObservation>? DiceRolled;

    [GeneratedRegex(@"(lancer d(?:e|'un) dé(?:\s+\d+)?\s*!|\(1-\d+\)\s*\d+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CustomDiceCommandRegex();

    [ActivatorUtilitiesConstructor]
    public ChatDiceRollFeed(
        IChatGui chatGui,
        IObjectTable objectTable,
        IDiceRollParser diceParser,
        IPlayerNameNormalizer nameNormalizer,
        IDicePatternProvider dicePatternProvider,
        ISystemMessageTracker systemMessageTracker)
        : this(chatGui, objectTable, diceParser, nameNormalizer, dicePatternProvider, systemMessageTracker, null) { }

    public ChatDiceRollFeed(
        IChatGui chatGui,
        IObjectTable objectTable,
        IDiceRollParser diceParser,
        IPlayerNameNormalizer nameNormalizer,
        IDicePatternProvider dicePatternProvider,
        ISystemMessageTracker systemMessageTracker,
        Func<IPlayerCharacter, uint>? worldIdReader) {

        this.chatGui = chatGui;
        this.objectTable = objectTable;
        this.diceParser = diceParser;
        this.nameNormalizer = nameNormalizer;
        this.dicePatternProvider = dicePatternProvider;
        this.systemMessageTracker = systemMessageTracker;
        this.worldIdReader = worldIdReader ?? (p => p.HomeWorld.RowId);

        this.dynamicDicePatterns = this.dicePatternProvider.GetLocalizedDicePatterns() ?? Array.Empty<Regex>();
        this.chatGui.ChatMessage += this.OnChatMessage;
    }

    private void OnChatMessage(IChatMessage message) => this.ProcessMessage(message);

    public void ProcessMessage(IChatMessage message) {
        if (message.Message == null) return;

        bool isDiceLogKind = IsDiceRollLogKind(message);
        if (!isDiceLogKind && !HasIconPayload(message.Message)) return;

        string messageText = message.Message.TextValue;
        if (string.IsNullOrWhiteSpace(messageText)) return;
        if (this.systemMessageTracker.IsSystemMessage(messageText)) return;
        if (!isDiceLogKind && !this.IsFallbackDiceRoll(messageText)) return;

        if (!this.diceParser.TryParse(messageText, out int roll, out int maxRoll)) return;

        var localPlayer = this.objectTable.LocalPlayer;
        string localName = localPlayer?.Name != null
            ? this.nameNormalizer.Normalize(localPlayer.Name.TextValue)
            : string.Empty;

        string sender = this.nameNormalizer.Normalize(ExtractTextWithCrossWorld(message.Sender));

        if (string.IsNullOrEmpty(sender))
            sender = this.ExtractSenderFromPlayerPayload(message.Message, localPlayer);

        bool isLocalRoll = IsLocalPlayerRollText(messageText);
        if (isLocalRoll && string.IsNullOrEmpty(sender))
            sender = localName;

        if (!isLocalRoll && !string.IsNullOrEmpty(localName) && !string.IsNullOrEmpty(sender))
            isLocalRoll = sender.Equals(localName, StringComparison.OrdinalIgnoreCase);

        this.DiceRolled?.Invoke(new DiceRollObservation(sender, isLocalRoll, roll, maxRoll));
    }

    private string ExtractSenderFromPlayerPayload(SeString messageString, IPlayerCharacter? localPlayer) {
        if (messageString.Payloads == null) return string.Empty;

        var playerPayload = messageString.Payloads.OfType<PlayerPayload>().FirstOrDefault();
        if (playerPayload == null) return string.Empty;

        string normalized = this.nameNormalizer.Normalize(playerPayload.PlayerName);
        if (string.IsNullOrEmpty(normalized) || normalized.Contains('@')) return normalized;

        try {
            if (localPlayer != null && playerPayload.World.IsValid) {
                uint localWorldId = this.worldIdReader(localPlayer);
                uint payloadWorldId = playerPayload.World.RowId;
                if (localWorldId != 0 && payloadWorldId != 0 && payloadWorldId != localWorldId) {
                    string worldName = playerPayload.World.Value.Name.ToString();
                    if (!string.IsNullOrEmpty(worldName)) return $"{normalized}@{worldName}";
                }
            }
        }
        catch { }

        return normalized;
    }

    private bool IsFallbackDiceRoll(string messageText) {
        if (CustomDiceCommandRegex().IsMatch(messageText)) return true;

        if (this.dynamicDicePatterns.Count == 0) {
            return messageText.Contains("you roll", StringComparison.OrdinalIgnoreCase) ||
                   messageText.Contains("obtenez", StringComparison.OrdinalIgnoreCase) ||
                   messageText.Contains("würfelst", StringComparison.OrdinalIgnoreCase);
        }

        return this.dynamicDicePatterns.Any(regex => regex.IsMatch(messageText));
    }

    private static bool IsDiceRollLogKind(IChatMessage message) {
        try {
            int baseKind = (int)message.LogKind & 0x7F;
            return baseKind == 73 || baseKind == 74 || baseKind == 75;
        }
        catch {
            return false;
        }
    }

    private static bool HasIconPayload(SeString seString) {
        if (seString.Payloads == null) return false;
        foreach (var payload in seString.Payloads)
            if (payload is IconPayload) return true;
        return false;
    }

    private static string ExtractTextWithCrossWorld(SeString? seString) {
        if (seString == null || seString.Payloads == null) return string.Empty;

        var sb = new StringBuilder();
        foreach (var payload in seString.Payloads) {
            if (payload is TextPayload tp) sb.Append(tp.Text);
            else if (payload is IconPayload) sb.Append('@');
        }

        return sb.ToString();
    }

    private static bool IsLocalPlayerRollText(string messageText) {
        return messageText.Contains("you roll", StringComparison.OrdinalIgnoreCase) ||
               messageText.Contains("vous obtenez", StringComparison.OrdinalIgnoreCase) ||
               messageText.Contains("vous jetez", StringComparison.OrdinalIgnoreCase) ||
               messageText.Contains("du würfelst", StringComparison.OrdinalIgnoreCase) ||
               messageText.Contains("を出した", StringComparison.Ordinal);
    }

    public void Dispose() {
        if (this.isDisposed) return;
        this.isDisposed = true;

        this.chatGui.ChatMessage -= this.OnChatMessage;
    }
}