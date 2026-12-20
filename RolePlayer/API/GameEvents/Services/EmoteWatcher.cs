namespace RolePlayer.API.GameEvents.Services;

using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using Lumina.Excel.Sheets;
using Microsoft.Extensions.DependencyInjection;
using RolePlayer.API.GameEvents.Contracts;
using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using System;
using System.Collections.Generic;

public class EmoteWatcher : IGameEventWatcher {
    private const int PruneIntervalFrames = 300;

    private IObjectTable objectTable;
    private IFramework framework;
    private IPlayerNameNormalizer nameNormalizer;
    private IDataManager dataManager;
    private ICondition? condition;
    private Func<IPlayerCharacter, uint> emoteIdReader;
    private Func<IPlayerCharacter, uint> worldIdReader;
    private Func<uint, string> worldNameResolver;

    private HashSet<string> participants = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<ulong, uint> previousEmotes = new();
    private Dictionary<uint, string> worldNameCache = new();
    private HashSet<ulong> activeEntityKeys = new();
    private List<ulong> staleKeysBuffer = new();
    private int cleanupCounter = 0;
    private bool isWatching;

    public event Action<GameEvent>? EventFired;
    public bool RestrictToParticipants { get; set; } = true;

    [ActivatorUtilitiesConstructor]
    public EmoteWatcher(
        IObjectTable objectTable,
        IFramework framework,
        IPlayerNameNormalizer nameNormalizer,
        IDataManager dataManager,
        ICondition condition)
        : this(objectTable, framework, nameNormalizer, dataManager, ReadNativeEmoteId, null, null, condition) { }

    public EmoteWatcher(
        IObjectTable objectTable,
        IFramework framework,
        IPlayerNameNormalizer nameNormalizer,
        IDataManager dataManager)
        : this(objectTable, framework, nameNormalizer, dataManager, ReadNativeEmoteId, null, null, null) { }

    public EmoteWatcher(
        IObjectTable objectTable,
        IFramework framework,
        IPlayerNameNormalizer nameNormalizer,
        IDataManager dataManager,
        Func<IPlayerCharacter, uint> emoteIdReader,
        Func<IPlayerCharacter, uint>? worldIdReader = null,
        Func<uint, string>? worldNameResolver = null,
        ICondition? condition = null) {

        this.objectTable = objectTable;
        this.framework = framework;
        this.nameNormalizer = nameNormalizer;
        this.dataManager = dataManager;
        this.condition = condition;
        this.emoteIdReader = emoteIdReader;
        this.worldIdReader = worldIdReader ?? ReadNativeWorldId;
        this.worldNameResolver = worldNameResolver ?? this.ResolveLuminaWorldName;
    }

    public void Start() {
        if (this.isWatching) return;
        this.previousEmotes.Clear();
        this.cleanupCounter = 0;
        this.framework.Update += this.OnFrameworkUpdate;
        this.isWatching = true;
    }

    public void Stop() {
        if (!this.isWatching) return;
        this.framework.Update -= this.OnFrameworkUpdate;
        this.isWatching = false;
        this.previousEmotes.Clear();
        this.activeEntityKeys.Clear();
        this.staleKeysBuffer.Clear();
    }

    public void SetParticipants(IEnumerable<string> participantNames) {
        this.participants = new HashSet<string>(participantNames, StringComparer.OrdinalIgnoreCase);
    }

    public void ClearParticipants() {
        this.participants.Clear();
    }

    private void OnFrameworkUpdate(IFramework fw) {
        if (this.condition != null &&
            (this.condition[ConditionFlag.BetweenAreas] ||
             this.condition[ConditionFlag.BetweenAreas51] ||
             this.condition[ConditionFlag.LoggingOut])) {
            return;
        }

        var localPlayer = this.objectTable.LocalPlayer;
        if (localPlayer == null) return;

        if (this.RestrictToParticipants && this.participants.Count == 0) return;

        bool shouldPrune = false;
        this.cleanupCounter++;
        if (this.cleanupCounter >= PruneIntervalFrames) {
            this.cleanupCounter = 0;
            if (this.previousEmotes.Count > 0) {
                shouldPrune = true;
                this.activeEntityKeys.Clear();
            }
        }

        uint localWorldId = this.worldIdReader(localPlayer);

        foreach (var obj in this.objectTable) {
            if (obj is not IPlayerCharacter chara) continue;

            ulong entityKey = ResolveEntityKey(chara);
            uint currentEmote = this.emoteIdReader(chara);

            if (shouldPrune && currentEmote != 0) this.activeEntityKeys.Add(entityKey);

            this.previousEmotes.TryGetValue(entityKey, out uint previousEmote);
            if (currentEmote == previousEmote) continue;

            if (currentEmote == 0) {
                this.previousEmotes.Remove(entityKey);
                continue;
            }

            this.previousEmotes[entityKey] = currentEmote;

            string name = this.ResolveFormattedPlayerName(chara, localWorldId);
            if (string.IsNullOrEmpty(name)) continue;

            if (this.RestrictToParticipants && !this.participants.Contains(name)) continue;

            this.EventFired?.Invoke(new EmoteGameEvent {
                Sender = name,
                EmoteId = currentEmote
            });
        }

        if (shouldPrune) this.PruneStaleEntities();
    }

    private string ResolveFormattedPlayerName(IPlayerCharacter chara, uint localWorldId) {
        if (chara.Name == null) return string.Empty;

        string name = this.nameNormalizer.Normalize(chara.Name.TextValue);
        if (string.IsNullOrEmpty(name)) return string.Empty;

        uint charaWorldId = this.worldIdReader(chara);
        if (charaWorldId != 0 && charaWorldId != localWorldId && !name.Contains('@')) {
            string worldName = this.worldNameResolver(charaWorldId);
            if (!string.IsNullOrEmpty(worldName)) name = $"{name}@{worldName}";
        }

        return name;
    }

    private string ResolveLuminaWorldName(uint worldId) {
        if (this.worldNameCache.TryGetValue(worldId, out var cachedName)) return cachedName;

        var worldSheet = this.dataManager.GetExcelSheet<World>();
        if (worldSheet == null) return string.Empty;

        var world = worldSheet.GetRowOrDefault(worldId);
        if (!world.HasValue) return string.Empty;

        string worldName = world.Value.Name.ToString();
        if (!string.IsNullOrEmpty(worldName)) this.worldNameCache[worldId] = worldName;
        return worldName;
    }

    private void PruneStaleEntities() {
        this.staleKeysBuffer.Clear();

        foreach (var key in this.previousEmotes.Keys)
            if (!this.activeEntityKeys.Contains(key)) this.staleKeysBuffer.Add(key);

        foreach (var staleKey in this.staleKeysBuffer) this.previousEmotes.Remove(staleKey);

        this.staleKeysBuffer.Clear();
        this.activeEntityKeys.Clear();
    }

    private static ulong ResolveEntityKey(IPlayerCharacter chara) {
        if (chara.GameObjectId != 0) return chara.GameObjectId;
        if (chara.EntityId != 0) return chara.EntityId;
        return (ulong)chara.Address;
    }

    private static unsafe uint ReadNativeEmoteId(IPlayerCharacter chara) {
        var ptr = (Character*)chara.Address;
        return ptr != null ? ptr->EmoteController.EmoteId : 0u;
    }

    private static uint ReadNativeWorldId(IPlayerCharacter chara) => chara.HomeWorld.RowId;

    public void Dispose() {
        this.Stop();
    }
}