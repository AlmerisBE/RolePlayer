namespace RolePlayer.Core.Emotes.Services;

using Dalamud.Plugin.Services;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.Core.Emotes.Models;
using RolePlayer.Core.Logging.Contracts;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

public class EmoteCacheService : IEmoteCache, IDisposable {
    private IRawEmoteRepository emoteRepository;
    private IPlayerUnlockState playerState;
    private IEmoteModState modState;
    private IUnlockSourceProvider unlockSourceProvider;
    private IFramework framework;
    private ILoggerService logger;

    private CancellationTokenSource cts = new();
    private volatile List<EnrichedEmote> cache = new();
    private List<EnrichedEmote>? completedCache;
    private Task? currentRefreshTask;
    private int refreshRequested = 0;
    private int requestedGeneration = 0;
    private volatile bool isRefreshing = false;
    private volatile bool isReady = false;
    private volatile bool isDisposed = false;

    public bool IsReady => this.isReady;
    public Task? CurrentRefreshTask => this.currentRefreshTask;

    public event Action? CacheUpdated;

    public EmoteCacheService(
        IRawEmoteRepository emoteRepository,
        IPlayerUnlockState playerState,
        IEmoteModState modState,
        IUnlockSourceProvider unlockSourceProvider,
        IFramework framework,
        ILoggerService logger) {

        this.emoteRepository = emoteRepository;
        this.playerState = playerState;
        this.modState = modState;
        this.unlockSourceProvider = unlockSourceProvider;
        this.framework = framework;
        this.logger = logger;

        this.modState.ModStateChanged += this.ForceRefresh;
        this.playerState.PlayerStateValid += this.ForceRefresh;
        this.unlockSourceProvider.SourcesUpdated += this.ForceRefresh;
        this.framework.Update += this.OnFrameworkUpdate;

        this.ForceRefresh();
    }

    public IReadOnlyList<EnrichedEmote> GetCachedEmotes() => this.cache;

    public void ForceRefresh() {
        if (this.isDisposed) return;
        Interlocked.Increment(ref this.requestedGeneration);
        Interlocked.Exchange(ref this.refreshRequested, 1);
    }

    private void OnFrameworkUpdate(IFramework fw) {
        if (this.isDisposed) return;

        var readyCache = Interlocked.Exchange(ref this.completedCache, null);
        if (readyCache != null) {
            this.cache = readyCache;
            this.isReady = true;
            this.CacheUpdated?.Invoke();
        }

        if (this.isRefreshing || !this.playerState.IsPlayerValid) return;
        if (Interlocked.Exchange(ref this.refreshRequested, 0) != 1) return;

        int generation = Volatile.Read(ref this.requestedGeneration);
        List<EnrichedEmote> snapshot;
        try {
            snapshot = this.emoteRepository.GetBaseEmotes().ToList();
            foreach (var emote in snapshot)
                emote.IsUnlocked = !emote.IsUnlockable || this.playerState.IsEmoteUnlocked(emote.Id);
        }
        catch (Exception ex) {
            this.logger.Error(ex, "[EmoteCacheService] Failed to build base emote snapshot on framework thread.");
            return;
        }

        this.isRefreshing = true;
        var token = this.cts.Token;
        this.currentRefreshTask = Task.Run(() => this.ResolveModsInBackground(snapshot, generation, token));
    }

    private void ResolveModsInBackground(List<EnrichedEmote> snapshot, int generation, CancellationToken token) {
        try {
            foreach (var emote in snapshot) {
                if (token.IsCancellationRequested || generation != Volatile.Read(ref this.requestedGeneration)) return;

                var modName = this.modState.GetModNameModifyingEmote(emote.Id);
                emote.IsModded = !string.IsNullOrEmpty(modName);
                emote.ModName = modName;
            }

            bool isCurrentGeneration = !token.IsCancellationRequested && generation == Volatile.Read(ref this.requestedGeneration);
            if (isCurrentGeneration) Interlocked.Exchange(ref this.completedCache, snapshot);
        }
        catch (OperationCanceledException) {
            // Expected during plugin disposal
        }
        catch (ObjectDisposedException) {
            // Expected during plugin disposal
        }
        catch (Exception ex) {
            if (!this.isDisposed) this.logger.Error(ex, "[EmoteCacheService] Background emote resolution failed.");
        }
        finally {
            this.isRefreshing = false;
        }
    }

    public void Dispose() {
        if (this.isDisposed) return;
        this.isDisposed = true;

        this.framework.Update -= this.OnFrameworkUpdate;
        this.modState.ModStateChanged -= this.ForceRefresh;
        this.playerState.PlayerStateValid -= this.ForceRefresh;
        this.unlockSourceProvider.SourcesUpdated -= this.ForceRefresh;
        Interlocked.Exchange(ref this.completedCache, null);

        var ctsToDispose = this.cts;
        try {
            ctsToDispose.Cancel();
        }
        catch (ObjectDisposedException) { }

        var pendingTask = this.currentRefreshTask;
        if (pendingTask == null || pendingTask.IsCompleted) {
            ctsToDispose.Dispose();
        }
        else {
            _ = pendingTask.ContinueWith(
                _ => ctsToDispose.Dispose(),
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }
    }
}