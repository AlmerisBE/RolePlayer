namespace RolePlayer.Core.Emotes.Services;

using Dalamud.Plugin.Services;
using Microsoft.Extensions.DependencyInjection;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.Core.Emotes.Models;
using System;
using System.Collections.Generic;

public class TargetEmoteTrackerService : ITargetEmoteTracker, IDisposable {
    private IPlayerStateProvider playerState;
    private ITargetStateProvider targetState;
    private IEmoteCache emoteCache;
    private IEmoteFallbackProvider fallbackProvider;
    private IIdleEmoteClassifier idleClassifier;
    private IFramework framework;
    private Func<DateTime> utcNowProvider;

    private Dictionary<uint, EnrichedEmote> indexedCache = new();
    private Dictionary<uint, EnrichedEmote> fallbackCache = new();

    private ulong lastTargetObjectId = 0;
    private uint lastRawEmoteId = 0;
    private uint lastEmoteId = 0;
    private string cachedTargetName = string.Empty;
    private bool hasActiveTarget = false;
    private bool isDisposed = false;

    public TargetEmoteSnapshot? CurrentTarget { get; private set; }
    public event Action<TargetEmoteSnapshot?>? TargetEmoteChanged;

    [ActivatorUtilitiesConstructor]
    public TargetEmoteTrackerService(
        IPlayerStateProvider playerState,
        ITargetStateProvider targetState,
        IEmoteCache emoteCache,
        IEmoteFallbackProvider fallbackProvider,
        IIdleEmoteClassifier idleClassifier,
        IFramework framework)
        : this(playerState, targetState, emoteCache, fallbackProvider, idleClassifier, framework, null) { }

    public TargetEmoteTrackerService(
        IPlayerStateProvider playerState,
        ITargetStateProvider targetState,
        IEmoteCache emoteCache,
        IEmoteFallbackProvider fallbackProvider,
        IIdleEmoteClassifier idleClassifier,
        IFramework framework,
        Func<DateTime>? utcNowProvider) {

        this.playerState = playerState;
        this.targetState = targetState;
        this.emoteCache = emoteCache;
        this.fallbackProvider = fallbackProvider;
        this.idleClassifier = idleClassifier;
        this.framework = framework;
        this.utcNowProvider = utcNowProvider ?? (() => DateTime.UtcNow);

        if (this.emoteCache.IsReady) this.RebuildIndex();

        this.emoteCache.CacheUpdated += this.OnCacheUpdated;
        this.framework.Update += this.OnFrameworkUpdate;
    }

    private void OnCacheUpdated() {
        this.RebuildIndex();
        this.fallbackCache.Clear();

        if (!this.hasActiveTarget || this.CurrentTarget == null || this.lastEmoteId == 0) return;

        if (this.idleClassifier.IsIdleEmote(this.lastEmoteId)) {
            this.lastEmoteId = 0;
            this.CurrentTarget = this.BuildSnapshot(
                this.lastTargetObjectId,
                this.cachedTargetName,
                this.CurrentTarget.IsPlayer,
                0,
                DateTime.MinValue);
            this.TargetEmoteChanged?.Invoke(this.CurrentTarget);
            return;
        }

        DateTime startedAt = this.CurrentTarget.StartedAtUtc;
        this.CurrentTarget = this.BuildSnapshot(
            this.lastTargetObjectId,
            this.cachedTargetName,
            this.CurrentTarget.IsPlayer,
            this.lastEmoteId,
            startedAt);
        this.TargetEmoteChanged?.Invoke(this.CurrentTarget);
    }

    private void RebuildIndex() {
        var emotes = this.emoteCache.GetCachedEmotes();
        var nextIndex = new Dictionary<uint, EnrichedEmote>(emotes.Count);

        foreach (var emote in emotes) nextIndex[emote.Id] = emote;

        this.indexedCache = nextIndex;
    }

    private void OnFrameworkUpdate(IFramework fw) {
        if (!this.playerState.IsPlayerValid || !this.targetState.TryGetTargetState(out var raw)) {
            this.ClearTargetIfPresent();
            return;
        }

        bool isSameTarget = this.hasActiveTarget && raw.TargetObjectId == this.lastTargetObjectId;
        if (isSameTarget && raw.ActiveEmoteId == this.lastRawEmoteId) return;

        this.lastRawEmoteId = raw.ActiveEmoteId;
        uint effectiveEmoteId = (raw.ActiveEmoteId != 0 && !this.idleClassifier.IsIdleEmote(raw.ActiveEmoteId))
            ? raw.ActiveEmoteId
            : 0u;

        if (isSameTarget && effectiveEmoteId == this.lastEmoteId) return;

        if (!isSameTarget) {
            this.lastTargetObjectId = raw.TargetObjectId;
            this.cachedTargetName = this.targetState.ResolveCurrentTargetName();
        }

        this.hasActiveTarget = true;
        this.lastEmoteId = effectiveEmoteId;

        DateTime startedAt = effectiveEmoteId != 0 ? this.utcNowProvider() : DateTime.MinValue;
        this.CurrentTarget = this.BuildSnapshot(
            raw.TargetObjectId,
            this.cachedTargetName,
            raw.IsPlayer,
            effectiveEmoteId,
            startedAt);
        this.TargetEmoteChanged?.Invoke(this.CurrentTarget);
    }

    private void ClearTargetIfPresent() {
        if (!this.hasActiveTarget) return;

        this.hasActiveTarget = false;
        this.lastTargetObjectId = 0;
        this.lastRawEmoteId = 0;
        this.lastEmoteId = 0;
        this.cachedTargetName = string.Empty;
        this.CurrentTarget = null;
        this.TargetEmoteChanged?.Invoke(null);
    }

    private TargetEmoteSnapshot BuildSnapshot(
        ulong targetObjectId,
        string targetName,
        bool isPlayer,
        uint emoteId,
        DateTime startedAtUtc) {

        if (emoteId == 0) {
            return new TargetEmoteSnapshot {
                TargetObjectId = targetObjectId,
                TargetName = targetName,
                IsPlayer = isPlayer,
                EmoteId = 0
            };
        }

        if (!this.indexedCache.TryGetValue(emoteId, out var vanillaEmote))
            vanillaEmote = this.ResolveAndCacheVanillaFallback(emoteId);

        bool isUnlocked = !vanillaEmote.IsUnlockable ||
                          (this.emoteCache.IsReady ? vanillaEmote.IsUnlocked : this.playerState.IsEmoteUnlocked(emoteId));

        return new TargetEmoteSnapshot {
            TargetObjectId = targetObjectId,
            TargetName = targetName,
            IsPlayer = isPlayer,
            EmoteId = vanillaEmote.Id,
            EmoteName = vanillaEmote.Name,
            IconId = vanillaEmote.IconId,
            Category = vanillaEmote.Category,
            LocalizedCommand = vanillaEmote.LocalizedCommand,
            EnglishCommand = vanillaEmote.EnglishCommand,
            IsUnlockedForLocalPlayer = isUnlocked,
            IsUnlockable = vanillaEmote.IsUnlockable,
            UnlockRequirement = vanillaEmote.UnlockRequirement,
            StartedAtUtc = startedAtUtc
        };
    }

    private EnrichedEmote ResolveAndCacheVanillaFallback(uint emoteId) {
        if (this.fallbackCache.TryGetValue(emoteId, out var cached)) return cached;

        var resolved = this.fallbackProvider.ResolveEmote(emoteId) ?? new EnrichedEmote {
            Id = emoteId,
            Name = $"Emote #{emoteId}"
        };

        this.fallbackCache[emoteId] = resolved;
        return resolved;
    }

    public void Dispose() {
        if (this.isDisposed) return;
        this.isDisposed = true;

        this.framework.Update -= this.OnFrameworkUpdate;
        this.emoteCache.CacheUpdated -= this.OnCacheUpdated;
    }
}