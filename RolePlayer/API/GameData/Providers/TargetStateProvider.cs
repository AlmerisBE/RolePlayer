namespace RolePlayer.API.GameData.Providers;

using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using Microsoft.Extensions.DependencyInjection;
using RolePlayer.API.GameEvents.Contracts;
using RolePlayer.Core.Emotes.Contracts;
using System;
using System.Collections.Generic;
using LuminaWorld = Lumina.Excel.Sheets.World;

public class TargetStateProvider : ITargetStateProvider {
    private ITargetManager targetManager;
    private IObjectTable objectTable;
    private IDataManager dataManager;
    private IPlayerNameNormalizer nameNormalizer;
    private Func<ICharacter, uint> emoteIdReader;
    private Func<IPlayerCharacter, uint> worldIdReader;
    private Func<uint, string> worldNameResolver;

    private Dictionary<uint, string> worldNameCache = new();

    [ActivatorUtilitiesConstructor]
    public TargetStateProvider(
        ITargetManager targetManager,
        IObjectTable objectTable,
        IDataManager dataManager,
        IPlayerNameNormalizer nameNormalizer)
        : this(targetManager, objectTable, dataManager, nameNormalizer, null, null, null) { }

    public TargetStateProvider(
        ITargetManager targetManager,
        IObjectTable objectTable,
        IDataManager dataManager,
        IPlayerNameNormalizer nameNormalizer,
        Func<ICharacter, uint>? emoteIdReader,
        Func<IPlayerCharacter, uint>? worldIdReader = null,
        Func<uint, string>? worldNameResolver = null) {

        this.targetManager = targetManager;
        this.objectTable = objectTable;
        this.dataManager = dataManager;
        this.nameNormalizer = nameNormalizer;
        this.emoteIdReader = emoteIdReader ?? ReadNativeEmoteId;
        this.worldIdReader = worldIdReader ?? (p => p.HomeWorld.RowId);
        this.worldNameResolver = worldNameResolver ?? this.ResolveLuminaWorldName;
    }

    public bool TryGetTargetState(out RawTargetState state) {
        if (this.objectTable.LocalPlayer == null) {
            state = default;
            return false;
        }

        if (this.GetEffectiveTarget() is not ICharacter chara) {
            state = default;
            return false;
        }

        ulong objectId = ResolveObjectKey(chara);
        uint emoteId = this.emoteIdReader(chara);
        state = new RawTargetState(objectId, emoteId, chara is IPlayerCharacter);
        return true;
    }

    public string ResolveCurrentTargetName() {
        var localPlayer = this.objectTable.LocalPlayer;
        if (localPlayer == null) return string.Empty;

        if (this.GetEffectiveTarget() is not ICharacter chara || chara.Name == null) return string.Empty;

        string normalized = this.nameNormalizer.Normalize(chara.Name.TextValue);
        if (string.IsNullOrEmpty(normalized)) return string.Empty;

        if (chara is IPlayerCharacter playerTarget && !normalized.Contains('@')) {
            uint targetWorldId = this.worldIdReader(playerTarget);
            uint localWorldId = this.worldIdReader(localPlayer);

            if (targetWorldId != 0 && localWorldId != 0 && targetWorldId != localWorldId) {
                string worldName = this.worldNameResolver(targetWorldId);
                if (!string.IsNullOrEmpty(worldName)) return $"{normalized}@{worldName}";
            }
        }

        return normalized;
    }

    private IGameObject? GetEffectiveTarget() {
        var softTarget = this.targetManager.SoftTarget;
        if (softTarget != null && softTarget.Address != nint.Zero) return softTarget;

        var hardTarget = this.targetManager.Target;
        if (hardTarget != null && hardTarget.Address != nint.Zero) return hardTarget;

        return null;
    }

    private string ResolveLuminaWorldName(uint worldId) {
        if (this.worldNameCache.TryGetValue(worldId, out var cached)) return cached;

        var sheet = this.dataManager.GetExcelSheet<LuminaWorld>();
        if (sheet == null) return string.Empty;

        var row = sheet.GetRowOrDefault(worldId);
        if (!row.HasValue) return string.Empty;

        string worldName = row.Value.Name.ToString();
        if (!string.IsNullOrEmpty(worldName)) this.worldNameCache[worldId] = worldName;
        return worldName;
    }

    private static ulong ResolveObjectKey(ICharacter chara) {
        if (chara.GameObjectId != 0) return chara.GameObjectId;
        if (chara.EntityId != 0) return chara.EntityId;
        return (ulong)chara.Address;
    }

    private static unsafe uint ReadNativeEmoteId(ICharacter chara) {
        var ptr = (Character*)chara.Address;
        return ptr != null ? ptr->EmoteController.EmoteId : 0u;
    }
}