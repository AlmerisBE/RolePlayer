namespace RolePlayer.Core.Emotes.Services;

using Dalamud.Plugin.Services;
using Microsoft.Extensions.DependencyInjection;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.Core.Emotes.Models;
using System;
using System.Collections.Generic;

public class ActiveEmoteTrackerService : IActiveEmoteTracker, IDisposable {
    private IPlayerStateProvider playerState;
    private IEmoteCache emoteCache;
    private IEmoteFallbackProvider fallbackProvider;
    private IEmoteModState modState;
    private IFramework framework;
    private Func<DateTime> utcNowProvider;

    private Dictionary<uint, EnrichedEmote> indexedCache = new();
    private Dictionary<uint, EnrichedEmote> fallbackCache = new();
    private uint lastActiveEmoteId = 0;
    private bool isDisposed = false;

    public ActiveEmoteSnapshot? CurrentEmote { get; private set; }
    public event Action<ActiveEmoteSnapshot?>? ActiveEmoteChanged;

    [ActivatorUtilitiesConstructor]
    public ActiveEmoteTrackerService(
        IPlayerStateProvider playerState,
        IEmoteCache emoteCache,
        IEmoteFallbackProvider fallbackProvider,
        IEmoteModState modState,
        IFramework framework)
        : this(playerState, emoteCache, fallbackProvider, modState, framework, null) { }

    public ActiveEmoteTrackerService(
        IPlayerStateProvider playerState,
        IEmoteCache emoteCache,
        IEmoteFallbackProvider fallbackProvider,
        IEmoteModState modState,
        IFramework framework,
        Func<DateTime>? utcNowProvider) {

        this.playerState = playerState;
        this.emoteCache = emoteCache;
        this.fallbackProvider = fallbackProvider;
        this.modState = modState;
        this.framework = framework;
        this.utcNowProvider = utcNowProvider ?? (() => DateTime.UtcNow);

        if (this.emoteCache.IsReady) this.RebuildIndex();

        this.emoteCache.CacheUpdated += this.OnCacheUpdated;
        this.framework.Update += this.OnFrameworkUpdate;
    }

    private void OnCacheUpdated() {
        this.RebuildIndex();
        this.fallbackCache.Clear();

        if (this.lastActiveEmoteId == 0) return;

        DateTime startedAt = this.CurrentEmote?.StartedAtUtc ?? this.utcNowProvider();
        this.CurrentEmote = this.BuildSnapshot(this.lastActiveEmoteId, startedAt);
        this.ActiveEmoteChanged?.Invoke(this.CurrentEmote);
    }

    private void RebuildIndex() {
        var emotes = this.emoteCache.GetCachedEmotes();
        var nextIndex = new Dictionary<uint, EnrichedEmote>(emotes.Count);

        foreach (var emote in emotes) nextIndex[emote.Id] = emote;

        this.indexedCache = nextIndex;
    }

    private void OnFrameworkUpdate(IFramework fw) {
        if (!this.playerState.IsPlayerValid) {
            this.ClearCurrentEmoteIfActive();
            return;
        }

        uint activeId = this.playerState.GetActiveEmoteId();
        if (activeId == this.lastActiveEmoteId) return;

        if (activeId == 0) {
            this.ClearCurrentEmoteIfActive();
            return;
        }

        this.lastActiveEmoteId = activeId;
        this.CurrentEmote = this.BuildSnapshot(activeId, this.utcNowProvider());
        this.ActiveEmoteChanged?.Invoke(this.CurrentEmote);
    }

    private void ClearCurrentEmoteIfActive() {
        if (this.lastActiveEmoteId == 0) return;

        this.lastActiveEmoteId = 0;
        this.CurrentEmote = null;
        this.ActiveEmoteChanged?.Invoke(null);
    }

    private ActiveEmoteSnapshot BuildSnapshot(uint emoteId, DateTime startedAtUtc) {
        if (!this.indexedCache.TryGetValue(emoteId, out var emote))
            emote = this.ResolveAndCacheFallback(emoteId);

        return new ActiveEmoteSnapshot {
            EmoteId = emote.Id,
            Name = emote.Name,
            IconId = emote.IconId,
            Category = emote.Category,
            LocalizedCommand = emote.LocalizedCommand,
            EnglishCommand = emote.EnglishCommand,
            IsUnlocked = emote.IsUnlocked,
            IsModded = emote.IsModded,
            ModName = emote.ModName,
            HasVariations = emote.HasVariations,
            StartedAtUtc = startedAtUtc
        };
    }

    private EnrichedEmote ResolveAndCacheFallback(uint emoteId) {
        if (this.fallbackCache.TryGetValue(emoteId, out var cached)) return cached;

        var resolved = this.fallbackProvider.ResolveEmote(emoteId) ?? new EnrichedEmote {
            Id = emoteId,
            Name = $"Emote #{emoteId}",
            HasVariations = EmoteVariationRegistry.HasVariations(emoteId)
        };

        string modName = this.modState.GetModNameModifyingEmote(emoteId);
        resolved.IsModded = !string.IsNullOrEmpty(modName);
        resolved.ModName = modName;
        resolved.IsUnlocked = !resolved.IsUnlockable || this.playerState.IsEmoteUnlocked(emoteId);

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