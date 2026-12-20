namespace RolePlayer.API.Penumbra.Providers;

using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Services;
using global::Penumbra.Api.Enums;
using global::Penumbra.Api.IpcSubscribers;
using Microsoft.Extensions.DependencyInjection;
using RolePlayer.API.Penumbra.Contracts;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.Core.Logging.Contracts;
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

public class PenumbraIpcProvider : IEmoteModState, IDisposable {
    private const int PollIntervalFrames = 30;
    private const int DebounceFrames = 15;
    private const int RecoveryProbeFrames = 300;
    private const long BurstWindowMs = 200;

    private sealed record ModCacheSnapshot(string RootPath, IReadOnlyDictionary<string, string> ModNames);
    private static readonly ModCacheSnapshot EmptySnapshot = new(string.Empty, new Dictionary<string, string>());

    private IDalamudPluginInterface pluginInterface;
    private IEmotePathProvider emotePathProvider;
    private ILoggerService logger;
    private IFramework framework;
    private IObjectTable objectTable;
    private Func<long> tickProvider;

    private ICallGateSubscriber<string, string> resolvePlayerPathSubscriber;
    private ApiVersion apiVersionSubscriber;
    private GetModList getModListSubscriber;
    private GetModDirectory getModDirectorySubscriber;

    private Action onPenumbraInitialized;
    private Action onPenumbraDisposed;
    private Action<ModSettingChange, Guid, string, bool> onModSettingChanged;

    private IDisposable? initializedSubscriber;
    private IDisposable? disposedSubscriber;
    private IDisposable? modSettingChangedSubscriber;

    private ModCacheSnapshot modCacheSnapshot = EmptySnapshot;
    private volatile bool isPenumbraAvailable = false;
    private volatile bool isDisposed = false;

    private readonly object stateLock = new();
    private List<uint> trackedEmotes = new();
    private Dictionary<uint, string> trackedModStates = new();
    private int frameCounter = 0;
    private int pollIndex = 0;

    private long lastImmediateRefreshTick = long.MinValue;
    private int pendingDebouncedRefresh = 0;
    private int debounceFrameCounter = 0;
    private int recoveryFrameCounter = 0;

    public event Action? ModStateChanged;

    [ActivatorUtilitiesConstructor]
    public PenumbraIpcProvider(
        IDalamudPluginInterface pluginInterface,
        IEmotePathProvider emotePathProvider,
        ILoggerService logger,
        IFramework framework,
        IObjectTable objectTable)
        : this(pluginInterface, emotePathProvider, logger, framework, objectTable, null) { }

    public PenumbraIpcProvider(
        IDalamudPluginInterface pluginInterface,
        IEmotePathProvider emotePathProvider,
        ILoggerService logger,
        IFramework framework,
        IObjectTable objectTable,
        Func<long>? tickProvider) {

        this.pluginInterface = pluginInterface;
        this.emotePathProvider = emotePathProvider;
        this.logger = logger;
        this.framework = framework;
        this.objectTable = objectTable;
        this.tickProvider = tickProvider ?? (() => Environment.TickCount64);

        this.resolvePlayerPathSubscriber = pluginInterface.GetIpcSubscriber<string, string>("Penumbra.ResolvePlayerPath");
        this.apiVersionSubscriber = new ApiVersion(pluginInterface);
        this.getModListSubscriber = new GetModList(pluginInterface);
        this.getModDirectorySubscriber = new GetModDirectory(pluginInterface);

        this.onPenumbraInitialized = () => {
            if (this.isDisposed) return;
            this.logger.Debug("[PenumbraIpcProvider] Penumbra initialized. Updating cache and triggering UI refresh.");
            this.UpdateModCache();
            this.TriggerRefresh();
        };

        this.onPenumbraDisposed = () => {
            if (this.isDisposed) return;
            this.logger.Debug("[PenumbraIpcProvider] Penumbra disposed. Clearing cache and disabling IPC polling.");
            this.isPenumbraAvailable = false;
            Interlocked.Exchange(ref this.modCacheSnapshot, EmptySnapshot);
            this.TriggerRefresh();
        };

        this.onModSettingChanged = this.NotifyModSettingChanged;

        try {
            this.initializedSubscriber = Initialized.Subscriber(this.pluginInterface, this.onPenumbraInitialized);
            this.disposedSubscriber = Disposed.Subscriber(this.pluginInterface, this.onPenumbraDisposed);
            this.modSettingChangedSubscriber = ModSettingChanged.Subscriber(this.pluginInterface, this.onModSettingChanged);
        }
        catch (Exception ex) {
            this.logger.Error(ex, "[PenumbraIpcProvider] Failed to subscribe to Penumbra static IPC events.");
        }

        this.UpdateModCache();
        this.framework.Update += this.OnFrameworkUpdate;
    }

    public void NotifyModSettingChanged(ModSettingChange type, Guid collectionId, string modDirectory, bool inherited) {
        if (this.isDisposed) return;

        long nowTick = this.tickProvider();
        lock (this.stateLock) {
            bool withinBurst = this.lastImmediateRefreshTick != long.MinValue && (nowTick - this.lastImmediateRefreshTick) < BurstWindowMs;
            if (withinBurst) {
                this.debounceFrameCounter = 0;
                Interlocked.Exchange(ref this.pendingDebouncedRefresh, 1);
                return;
            }

            this.lastImmediateRefreshTick = nowTick;
        }

        this.logger.Debug($"[PenumbraIpcProvider] ModSettingChanged event detected (Type: {type}, Mod: {modDirectory}). Updating cache and triggering UI refresh.");
        this.UpdateModCache();
        this.TriggerRefresh();
    }

    private void TriggerRefresh() {
        lock (this.stateLock) {
            this.trackedEmotes.Clear();
            this.trackedModStates.Clear();
            this.pollIndex = 0;
        }

        if (!this.isDisposed) this.ModStateChanged?.Invoke();
    }

    private void OnFrameworkUpdate(IFramework fw) {
        if (this.isDisposed) return;

        if (Volatile.Read(ref this.pendingDebouncedRefresh) == 1) {
            bool shouldFlush = false;
            lock (this.stateLock) {
                this.debounceFrameCounter++;
                if (this.debounceFrameCounter >= DebounceFrames) {
                    this.debounceFrameCounter = 0;
                    Interlocked.Exchange(ref this.pendingDebouncedRefresh, 0);
                    shouldFlush = true;
                }
            }

            if (shouldFlush) {
                lock (this.stateLock) this.lastImmediateRefreshTick = this.tickProvider();
                this.UpdateModCache();
                this.TriggerRefresh();
                return;
            }
        }

        if (this.objectTable.LocalPlayer == null) return;

        if (!this.isPenumbraAvailable) {
            this.recoveryFrameCounter++;
            if (this.recoveryFrameCounter < RecoveryProbeFrames) return;
            this.recoveryFrameCounter = 0;

            if (this.ProbeApiAvailable()) {
                this.logger.Debug("[PenumbraIpcProvider] Penumbra IPC recovered. Rebuilding mod cache.");
                this.UpdateModCache();
                this.TriggerRefresh();
            }
            return;
        }

        this.recoveryFrameCounter = 0;
        this.frameCounter++;
        if (this.frameCounter < PollIntervalFrames) return;
        this.frameCounter = 0;

        uint emoteId;
        string? cachedModName;

        lock (this.stateLock) {
            if (this.trackedEmotes.Count == 0) return;
            if (this.pollIndex >= this.trackedEmotes.Count) this.pollIndex = 0;

            emoteId = this.trackedEmotes[this.pollIndex];
            this.pollIndex++;

            if (!this.trackedModStates.TryGetValue(emoteId, out cachedModName)) return;
        }

        string currentModName = this.ResolveEffectiveModName(emoteId);

        if (!string.Equals(cachedModName, currentModName, StringComparison.OrdinalIgnoreCase)) {
            this.logger.Debug($"[PenumbraIpcProvider] Smart polling detected effective mod change for emote {emoteId}. Triggering refresh.");
            this.TriggerRefresh();
        }
    }

    private void UpdateModCache() {
        this.isPenumbraAvailable = this.ProbeApiAvailable();
        if (!this.isPenumbraAvailable) {
            Interlocked.Exchange(ref this.modCacheSnapshot, EmptySnapshot);
            return;
        }

        try {
            string rootPath = this.getModDirectorySubscriber.Invoke() ?? string.Empty;
            var mods = this.getModListSubscriber.Invoke();

            var newCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (mods != null)
                foreach (var kvp in mods) newCache[kvp.Key] = kvp.Value;

            Interlocked.Exchange(ref this.modCacheSnapshot, new ModCacheSnapshot(rootPath, newCache));
        }
        catch (Exception ex) {
            this.logger.Verbose($"[PenumbraIpcProvider] Failed to refresh Mod Directory or Mod List: {ex.Message}");
            Interlocked.Exchange(ref this.modCacheSnapshot, EmptySnapshot);
        }
    }

    private bool ProbeApiAvailable() {
        try {
            this.apiVersionSubscriber.Invoke();
            return true;
        }
        catch {
            return false;
        }
    }

    public string GetModNameModifyingEmote(uint emoteId) {
        string modName = this.ResolveEffectiveModName(emoteId);

        lock (this.stateLock) {
            if (!this.trackedModStates.ContainsKey(emoteId)) this.trackedEmotes.Add(emoteId);
            this.trackedModStates[emoteId] = modName;
        }

        return modName;
    }

    private string ResolveEffectiveModName(uint emoteId) {
        if (!this.isPenumbraAvailable || this.isDisposed) return string.Empty;

        var gamePaths = this.emotePathProvider.GetEmoteGamePaths(emoteId);
        if (gamePaths == null) return string.Empty;

        var snapshot = Volatile.Read(ref this.modCacheSnapshot);

        foreach (var gamePath in gamePaths) {
            if (string.IsNullOrEmpty(gamePath)) continue;

            string? resolvedPath;
            try {
                resolvedPath = this.resolvePlayerPathSubscriber.InvokeFunc(gamePath);
            }
            catch (Exception ex) {
                this.logger.Verbose($"[PenumbraIpcProvider] IPC path resolution failed for '{gamePath}': {ex.Message}");
                this.isPenumbraAvailable = false;
                return string.Empty;
            }

            if (resolvedPath != null && !resolvedPath.Equals(gamePath, StringComparison.OrdinalIgnoreCase))
                return ExtractModNameFromPath(resolvedPath, snapshot);
        }

        return string.Empty;
    }

    private static string ExtractModNameFromPath(string resolvedPath, ModCacheSnapshot snapshot) {
        try {
            if (!string.IsNullOrEmpty(snapshot.RootPath) && resolvedPath.StartsWith(snapshot.RootPath, StringComparison.OrdinalIgnoreCase)) {
                var relativePath = resolvedPath.Substring(snapshot.RootPath.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                var parts = relativePath.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries);

                if (parts.Length > 0) {
                    var modDirectory = parts[0];
                    if (snapshot.ModNames.TryGetValue(modDirectory, out var realModName)) return realModName;
                    return modDirectory;
                }
            }

            var fallbackParts = resolvedPath.Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries);
            int pivotIndex = -1;

            for (int i = 0; i < fallbackParts.Length; i++) {
                if (fallbackParts[i].Equals("chara", StringComparison.OrdinalIgnoreCase) || fallbackParts[i].Equals("animation", StringComparison.OrdinalIgnoreCase)) {
                    pivotIndex = i;
                    break;
                }
            }

            if (pivotIndex > 0) {
                var modDirectory = fallbackParts[pivotIndex - 1];
                if (snapshot.ModNames.TryGetValue(modDirectory, out var realModName)) return realModName;
                return modDirectory;
            }

            return "Modded Emote";
        }
        catch {
            return "Modded Emote";
        }
    }

    public void Dispose() {
        if (this.isDisposed) return;
        this.isDisposed = true;

        this.framework.Update -= this.OnFrameworkUpdate;
        Interlocked.Exchange(ref this.pendingDebouncedRefresh, 0);

        try {
            if (this.initializedSubscriber != null) this.initializedSubscriber.Dispose();
            if (this.disposedSubscriber != null) this.disposedSubscriber.Dispose();
            if (this.modSettingChangedSubscriber != null) this.modSettingChangedSubscriber.Dispose();
        }
        catch (Exception ex) {
            this.logger.Error(ex, "[PenumbraIpcProvider] Error during IPC unsubscription.");
        }
    }
}