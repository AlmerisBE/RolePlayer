namespace RolePlayer.API.GameEvents.Services;

using Dalamud.Game.Chat;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.Text;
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
    private IClientState? clientState;
    private ICondition? condition;
    private IDiceRollParser diceParser;
    private IPlayerNameNormalizer nameNormalizer;
    private IDicePatternProvider dicePatternProvider;
    private ISystemMessageTracker systemMessageTracker;
    private Func<IPlayerCharacter, uint> worldIdReader;

    private IReadOnlyList<Regex> dynamicDicePatterns;
    private bool isDisposed = false;

    public event Action<DiceRollObservation>? DiceRolled;

    [GeneratedRegex(
        @"(?:random!\s*(?:\(1-\d+\))?|lancer\s+d(?:e|'un)\s+d[ée](?:\s+\d+)?\s*!|vous\s+jetez\s+les\s+d[ée]s|\byou\s+roll\s+a\s+\d+|\brolls\s+a\s+\d+|\bwürfel(?:n!|t|st)\b|ダイス！|\(1-\d+\)\s*\d+)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ExplicitDiceRollRegex();

    [ActivatorUtilitiesConstructor]
    public ChatDiceRollFeed(
        IChatGui chatGui,
        IObjectTable objectTable,
        IClientState clientState,
        ICondition condition,
        IDiceRollParser diceParser,
        IPlayerNameNormalizer nameNormalizer,
        IDicePatternProvider dicePatternProvider,
        ISystemMessageTracker systemMessageTracker)
        : this(chatGui, objectTable, diceParser, nameNormalizer, dicePatternProvider, systemMessageTracker, null, clientState, condition) { }

    public ChatDiceRollFeed(
        IChatGui chatGui,
        IObjectTable objectTable,
        IDiceRollParser diceParser,
        IPlayerNameNormalizer nameNormalizer,
        IDicePatternProvider dicePatternProvider,
        ISystemMessageTracker systemMessageTracker,
        Func<IPlayerCharacter, uint>? worldIdReader = null,
        IClientState? clientState = null,
        ICondition? condition = null) {

        this.chatGui = chatGui;
        this.objectTable = objectTable;
        this.clientState = clientState;
        this.condition = condition;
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
        if (this.IsTransitioningOrOffline()) return;

        var localPlayer = this.objectTable.LocalPlayer;
        if (localPlayer == null || localPlayer.Name == null) return;

        if (!IsEligibleDiceMessage(message)) return;

        string messageText = message.Message.TextValue;
        if (string.IsNullOrWhiteSpace(messageText)) return;
        if (this.systemMessageTracker.IsSystemMessage(messageText)) return;
        if (!this.IsVerifiedDiceRollText(messageText)) return;

        if (!this.diceParser.TryParse(messageText, out int roll, out int maxRoll)) return;
        if (maxRoll < 2 || maxRoll > 999 || roll < 0 || roll > maxRoll) return;

        string localName = this.nameNormalizer.Normalize(localPlayer.Name.TextValue);
        string sender = this.nameNormalizer.Normalize(ExtractTextWithCrossWorld(message.Sender));

        if (string.IsNullOrEmpty(sender)) sender = this.ExtractSenderFromPlayerPayload(message.Message, localPlayer);

        bool isLocalRoll = message.SourceKind == XivChatRelationKind.LocalPlayer || IsLocalPlayerRollText(messageText);
        if (isLocalRoll && string.IsNullOrEmpty(sender)) sender = localName;
        if (!isLocalRoll && !string.IsNullOrEmpty(localName)) isLocalRoll = sender.Equals(localName, StringComparison.OrdinalIgnoreCase);

        this.DiceRolled?.Invoke(new DiceRollObservation(sender, isLocalRoll, roll, maxRoll));
    }

    private bool IsTransitioningOrOffline() {
        if (this.clientState != null && !this.clientState.IsLoggedIn) return true;
        if (this.condition == null) return false;
        return this.condition[ConditionFlag.BetweenAreas] ||
               this.condition[ConditionFlag.BetweenAreas51] ||
               this.condition[ConditionFlag.LoggingOut];
    }

    private static bool IsEligibleDiceMessage(IChatMessage message) {
        if (IsRandomNumberLogKind(message.LogKind)) return true;
        if (IsExcludedNonDiceLogKind(message.LogKind)) return false;
        return HasDiceIconPayload(message.Message);
    }

    private static bool IsRandomNumberLogKind(XivChatType logKind) {
        if (logKind == XivChatType.RandomNumber) return true;
        int raw = (int)logKind;
        return raw > 127 && (raw & 0x7F) == (int)XivChatType.RandomNumber;
    }

    private static bool IsExcludedNonDiceLogKind(XivChatType logKind) {
        return logKind is XivChatType.None
            or XivChatType.Debug
            or XivChatType.Say
            or XivChatType.ErrorMessage
            or XivChatType.NPCDialogue
            or XivChatType.LootNotice
            or XivChatType.Progress
            or XivChatType.LootRoll
            or XivChatType.Sign
            or XivChatType.NoviceNetworkSystem
            or XivChatType.Orchestrion;
    }

    private static bool HasDiceIconPayload(SeString seString) {
        if (seString.Payloads == null) return false;
        foreach (var payload in seString.Payloads) {
            if (payload is IconPayload { Icon: BitmapFontIcon.Dice }) return true;
        }
        return false;
    }

    private bool IsVerifiedDiceRollText(string messageText) {
        if (ExplicitDiceRollRegex().IsMatch(messageText)) return true;
        foreach (var regex in this.dynamicDicePatterns) {
            if (regex.IsMatch(messageText)) return true;
        }
        return false;
    }

    private string ExtractSenderFromPlayerPayload(SeString messageString, IPlayerCharacter localPlayer) {
        if (messageString.Payloads == null) return string.Empty;

        var playerPayload = messageString.Payloads.OfType<PlayerPayload>().FirstOrDefault();
        if (playerPayload == null) return string.Empty;

        string normalized = this.nameNormalizer.Normalize(playerPayload.PlayerName);
        if (string.IsNullOrEmpty(normalized) || normalized.Contains('@')) return normalized;

        try {
            if (playerPayload.World.IsValid) {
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

    private static string ExtractTextWithCrossWorld(SeString? seString) {
        if (seString == null || seString.Payloads == null) return string.Empty;

        var sb = new StringBuilder();
        foreach (var payload in seString.Payloads) {
            if (payload is TextPayload tp) sb.Append(tp.Text);
            else if (payload is IconPayload && sb.Length > 0) sb.Append('@');
        }

        return sb.ToString();
    }

    private static bool IsLocalPlayerRollText(string messageText) {
        return messageText.Contains("you roll", StringComparison.OrdinalIgnoreCase) ||
               messageText.Contains("vous obtenez", StringComparison.OrdinalIgnoreCase) ||
               messageText.Contains("vous jetez", StringComparison.OrdinalIgnoreCase) ||
               messageText.Contains("du würfelst", StringComparison.OrdinalIgnoreCase);
    }

    public void Dispose() {
        if (this.isDisposed) return;
        this.isDisposed = true;

        this.chatGui.ChatMessage -= this.OnChatMessage;
    }
}