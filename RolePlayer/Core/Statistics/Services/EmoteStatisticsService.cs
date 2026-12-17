namespace RolePlayer.Core.Statistics.Services;

using Dalamud.Plugin.Services;
using Microsoft.Extensions.DependencyInjection;
using RolePlayer.Core.Configuration.Contracts;
using RolePlayer.Core.Configuration.Models;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.Core.Emotes.Models;
using RolePlayer.Core.Statistics.Contracts;
using RolePlayer.Core.Statistics.Models;
using System;
using System.Collections.Generic;
using System.Linq;

public class EmoteStatisticsService : IEmoteStatisticsService, IDisposable {
    private const double SaveDebounceSeconds = 5.0;

    private IActiveEmoteTracker activeEmoteTracker;
    private IConfigurationService configService;
    private IEmoteCache emoteCache;
    private IEmoteFallbackProvider fallbackProvider;
    private IIdleEmoteClassifier idleClassifier;
    private IFramework framework;
    private Func<DateTime> utcNowProvider;

    private Dictionary<uint, EnrichedEmote> indexedEmotes = new();
    private Dictionary<uint, EnrichedEmote> fallbackEmotes = new();
    private CharacterStatistics? lastSanitizedInstance;

    private CharacterStatistics? activeStatsTarget;
    private uint activeEmoteId = 0;
    private DateTime activeStartedAtUtc = DateTime.MinValue;
    private string activeModName = string.Empty;
    private bool activeModRecorded = false;

    private bool isDirty = false;
    private DateTime lastDirtyUtc = DateTime.MinValue;
    private bool isDisposed = false;

    public event Action? StatisticsChanged;

    public int TotalEmoteExecutions => this.GetCurrentStats().TotalEmotePlays;
    public int TotalModdedExecutions => this.GetCurrentStats().TotalModdedPlays;
    public int SessionEmoteExecutions { get; private set; } = 0;
    public int DistinctEmotesUsedCount => this.GetCurrentStats().Emotes.Count;
    public int DistinctModsUsedCount => this.GetCurrentStats().Mods.Count;

    [ActivatorUtilitiesConstructor]
    public EmoteStatisticsService(
        IActiveEmoteTracker activeEmoteTracker,
        IConfigurationService configService,
        IEmoteCache emoteCache,
        IEmoteFallbackProvider fallbackProvider,
        IIdleEmoteClassifier idleClassifier,
        IFramework framework)
        : this(activeEmoteTracker, configService, emoteCache, fallbackProvider, idleClassifier, framework, null) { }

    public EmoteStatisticsService(
        IActiveEmoteTracker activeEmoteTracker,
        IConfigurationService configService,
        IEmoteCache emoteCache,
        IEmoteFallbackProvider fallbackProvider,
        IIdleEmoteClassifier idleClassifier,
        IFramework framework,
        Func<DateTime>? utcNowProvider) {

        this.activeEmoteTracker = activeEmoteTracker;
        this.configService = configService;
        this.emoteCache = emoteCache;
        this.fallbackProvider = fallbackProvider;
        this.idleClassifier = idleClassifier;
        this.framework = framework;
        this.utcNowProvider = utcNowProvider ?? (() => DateTime.UtcNow);

        if (this.emoteCache.IsReady) this.RebuildEmoteIndex();

        this.emoteCache.CacheUpdated += this.OnCacheUpdated;
        this.configService.ProfileLoaded += this.OnProfileLoaded;
        this.activeEmoteTracker.ActiveEmoteChanged += this.OnActiveEmoteChanged;
        this.framework.Update += this.OnFrameworkUpdate;

        this.GetCurrentStats();

        if (this.activeEmoteTracker.CurrentEmote != null)
            this.OnActiveEmoteChanged(this.activeEmoteTracker.CurrentEmote);
    }

    private void OnCacheUpdated() {
        this.RebuildEmoteIndex();
        this.fallbackEmotes.Clear();
        this.lastSanitizedInstance = null;

        if (this.SanitizeIdleEntries(this.GetCurrentStats()))
            this.StatisticsChanged?.Invoke();
    }

    private void RebuildEmoteIndex() {
        var cached = this.emoteCache.GetCachedEmotes();
        var next = new Dictionary<uint, EnrichedEmote>(cached.Count);

        foreach (var emote in cached) next[emote.Id] = emote;

        this.indexedEmotes = next;
    }

    private void OnProfileLoaded() {
        if (this.activeEmoteId != 0)
            this.FinalizeCurrentActivation(this.utcNowProvider());

        this.lastSanitizedInstance = null;
        this.SessionEmoteExecutions = 0;
        this.GetCurrentStats();
        this.StatisticsChanged?.Invoke();
    }

    private void OnActiveEmoteChanged(ActiveEmoteSnapshot? snapshot) {
        DateTime nowUtc = this.utcNowProvider();

        if (snapshot == null || this.idleClassifier.IsIdleEmote(snapshot.EmoteId)) {
            if (this.activeEmoteId == 0) return;

            this.FinalizeCurrentActivation(nowUtc);
            this.MarkDirty(nowUtc);
            this.StatisticsChanged?.Invoke();
            return;
        }

        if (snapshot.EmoteId == this.activeEmoteId && snapshot.StartedAtUtc == this.activeStartedAtUtc) {
            if (!this.activeModRecorded &&
                this.activeStatsTarget != null &&
                snapshot.IsModded &&
                !string.IsNullOrWhiteSpace(snapshot.ModName)) {

                RecordModExecution(this.activeStatsTarget, snapshot.ModName, snapshot.EmoteId, snapshot.StartedAtUtc);
                this.activeModName = snapshot.ModName;
                this.activeModRecorded = true;
                this.MarkDirty(nowUtc);
                this.StatisticsChanged?.Invoke();
            }
            return;
        }

        if (this.activeEmoteId != 0) this.FinalizeCurrentActivation(nowUtc);

        var stats = this.GetCurrentStats();
        DateTime startedUtc = snapshot.StartedAtUtc != DateTime.MinValue ? snapshot.StartedAtUtc : nowUtc;

        stats.TotalEmotePlays++;
        this.SessionEmoteExecutions++;

        if (!stats.Emotes.TryGetValue(snapshot.EmoteId, out var emoteEntry)) {
            emoteEntry = new EmoteStatEntry { EmoteId = snapshot.EmoteId };
            stats.Emotes[snapshot.EmoteId] = emoteEntry;
        }

        emoteEntry.PlayCount++;
        emoteEntry.LastUsedUtc = startedUtc;

        this.activeStatsTarget = stats;
        this.activeEmoteId = snapshot.EmoteId;
        this.activeStartedAtUtc = startedUtc;

        if (snapshot.IsModded && !string.IsNullOrWhiteSpace(snapshot.ModName)) {
            RecordModExecution(stats, snapshot.ModName, snapshot.EmoteId, startedUtc);
            this.activeModName = snapshot.ModName;
            this.activeModRecorded = true;
        }
        else {
            this.activeModName = string.Empty;
            this.activeModRecorded = false;
        }

        this.MarkDirty(nowUtc);
        this.StatisticsChanged?.Invoke();
    }

    private static void RecordModExecution(CharacterStatistics stats, string modName, uint emoteId, DateTime timestampUtc) {
        string cleanModName = modName.Trim();
        if (string.IsNullOrEmpty(cleanModName)) return;

        stats.TotalModdedPlays++;

        if (!stats.Mods.TryGetValue(cleanModName, out var modEntry)) {
            modEntry = new ModStatEntry { ModName = cleanModName };
            stats.Mods[cleanModName] = modEntry;
        }

        if (modEntry.UsedEmoteIds == null) modEntry.UsedEmoteIds = new HashSet<uint>();

        modEntry.ModName = cleanModName;
        modEntry.PlayCount++;
        modEntry.LastUsedUtc = timestampUtc;
        modEntry.UsedEmoteIds.Add(emoteId);
    }

    private void FinalizeCurrentActivation(DateTime nowUtc) {
        if (this.activeEmoteId == 0 || this.activeStatsTarget == null) return;

        double elapsedSeconds = Math.Max(0.0, (nowUtc - this.activeStartedAtUtc).TotalSeconds);

        if (elapsedSeconds > 0.0) {
            if (this.activeStatsTarget.Emotes.TryGetValue(this.activeEmoteId, out var emoteEntry))
                emoteEntry.TotalDurationSeconds += elapsedSeconds;

            if (!string.IsNullOrEmpty(this.activeModName) &&
                this.activeStatsTarget.Mods.TryGetValue(this.activeModName, out var modEntry)) {
                modEntry.TotalDurationSeconds += elapsedSeconds;
            }
        }

        this.activeStatsTarget = null;
        this.activeEmoteId = 0;
        this.activeStartedAtUtc = DateTime.MinValue;
        this.activeModName = string.Empty;
        this.activeModRecorded = false;
    }

    private void OnFrameworkUpdate(IFramework fw) {
        if (!this.isDirty) return;

        if ((this.utcNowProvider() - this.lastDirtyUtc).TotalSeconds >= SaveDebounceSeconds)
            this.FlushSave();
    }

    private void MarkDirty(DateTime nowUtc) {
        if (!this.isDirty) this.lastDirtyUtc = nowUtc;
        this.isDirty = true;
    }

    private void FlushSave() {
        this.isDirty = false;
        this.configService.Save();
    }

    public int GetEmotePlayCount(uint emoteId) {
        if (this.idleClassifier.IsIdleEmote(emoteId)) return 0;

        var stats = this.GetCurrentStats();
        return stats.Emotes.TryGetValue(emoteId, out var entry) ? entry.PlayCount : 0;
    }

    public IReadOnlyList<EmoteUsageSummary> GetTopEmotes(int maxCount = 0) {
        var stats = this.GetCurrentStats();
        if (stats.Emotes.Count == 0) return Array.Empty<EmoteUsageSummary>();

        DateTime nowUtc = this.utcNowProvider();
        int totalPlays = Math.Max(1, stats.TotalEmotePlays);
        var list = new List<EmoteUsageSummary>(stats.Emotes.Count);

        foreach (var entry in stats.Emotes.Values) {
            if (this.idleClassifier.IsIdleEmote(entry.EmoteId)) continue;

            var metadata = this.ResolveEmoteMetadata(entry.EmoteId);
            double liveExtra = (ReferenceEquals(this.activeStatsTarget, stats) && this.activeEmoteId == entry.EmoteId)
                ? Math.Max(0.0, (nowUtc - this.activeStartedAtUtc).TotalSeconds)
                : 0.0;

            list.Add(new EmoteUsageSummary {
                EmoteId = entry.EmoteId,
                Name = metadata.Name,
                IconId = metadata.IconId,
                Command = metadata.LocalizedCommand,
                IsUnlocked = metadata.IsUnlocked,
                IsModded = metadata.IsModded,
                ActiveModName = metadata.ModName,
                PlayCount = entry.PlayCount,
                UsageShare = Math.Clamp((float)entry.PlayCount / totalPlays, 0f, 1f),
                TotalDuration = TimeSpan.FromSeconds(entry.TotalDurationSeconds + liveExtra),
                LastUsedUtc = entry.LastUsedUtc
            });
        }

        IEnumerable<EmoteUsageSummary> ordered = list
            .OrderByDescending(e => e.PlayCount)
            .ThenByDescending(e => e.TotalDuration)
            .ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase);

        if (maxCount > 0) ordered = ordered.Take(maxCount);
        return ordered.ToList();
    }

    public IReadOnlyList<ModUsageSummary> GetTopMods(int maxCount = 0) {
        var stats = this.GetCurrentStats();
        if (stats.Mods.Count == 0) return Array.Empty<ModUsageSummary>();

        DateTime nowUtc = this.utcNowProvider();
        int totalModded = Math.Max(1, stats.TotalModdedPlays);
        var list = new List<ModUsageSummary>(stats.Mods.Count);

        foreach (var entry in stats.Mods.Values) {
            bool isCurrentlyRunning = ReferenceEquals(this.activeStatsTarget, stats) &&
                                      !string.IsNullOrEmpty(this.activeModName) &&
                                      entry.ModName.Equals(this.activeModName, StringComparison.OrdinalIgnoreCase);

            double liveExtra = isCurrentlyRunning
                ? Math.Max(0.0, (nowUtc - this.activeStartedAtUtc).TotalSeconds)
                : 0.0;

            list.Add(new ModUsageSummary {
                ModName = entry.ModName,
                PlayCount = entry.PlayCount,
                UsageShare = Math.Clamp((float)entry.PlayCount / totalModded, 0f, 1f),
                DistinctEmotesCount = entry.UsedEmoteIds?.Count ?? 0,
                TotalDuration = TimeSpan.FromSeconds(entry.TotalDurationSeconds + liveExtra),
                LastUsedUtc = entry.LastUsedUtc
            });
        }

        IEnumerable<ModUsageSummary> ordered = list
            .OrderByDescending(m => m.PlayCount)
            .ThenByDescending(m => m.TotalDuration)
            .ThenBy(m => m.ModName, StringComparer.OrdinalIgnoreCase);

        if (maxCount > 0) ordered = ordered.Take(maxCount);
        return ordered.ToList();
    }

    public void ResetCharacterStatistics() {
        var stats = this.GetCurrentStats();

        if (ReferenceEquals(this.activeStatsTarget, stats)) {
            this.activeStatsTarget = null;
            this.activeEmoteId = 0;
            this.activeStartedAtUtc = DateTime.MinValue;
            this.activeModName = string.Empty;
            this.activeModRecorded = false;
        }

        stats.TotalEmotePlays = 0;
        stats.TotalModdedPlays = 0;
        stats.Emotes.Clear();
        stats.Mods.Clear();
        this.SessionEmoteExecutions = 0;

        this.FlushSave();
        this.StatisticsChanged?.Invoke();
    }

    public void ResetSessionStatistics() {
        this.SessionEmoteExecutions = 0;
        this.StatisticsChanged?.Invoke();
    }

    private EnrichedEmote ResolveEmoteMetadata(uint emoteId) {
        if (this.indexedEmotes.TryGetValue(emoteId, out var cached)) return cached;
        if (this.fallbackEmotes.TryGetValue(emoteId, out var fallback)) return fallback;

        var resolved = this.fallbackProvider.ResolveEmote(emoteId) ?? new EnrichedEmote {
            Id = emoteId,
            Name = $"Emote #{emoteId}"
        };

        this.fallbackEmotes[emoteId] = resolved;
        return resolved;
    }

    private CharacterStatistics GetCurrentStats() {
        var profile = this.configService.GetCurrentProfile();
        var stats = EnsureNormalized(profile);

        if (!ReferenceEquals(stats, this.lastSanitizedInstance)) {
            this.lastSanitizedInstance = stats;
            this.SanitizeIdleEntries(stats);
        }

        return stats;
    }

    private bool SanitizeIdleEntries(CharacterStatistics stats) {
        if (stats.Emotes.Count == 0 && stats.Mods.Count == 0) return false;

        List<uint>? idleKeys = null;
        foreach (var emoteId in stats.Emotes.Keys) {
            if (!this.idleClassifier.IsIdleEmote(emoteId)) continue;
            idleKeys ??= new List<uint>();
            idleKeys.Add(emoteId);
        }

        bool changed = false;

        if (idleKeys != null) {
            foreach (var idleId in idleKeys) stats.Emotes.Remove(idleId);
            stats.TotalEmotePlays = stats.Emotes.Values.Sum(e => e.PlayCount);
            changed = true;
        }

        List<string>? idleOnlyModKeys = null;
        foreach (var kvp in stats.Mods) {
            var usedIds = kvp.Value.UsedEmoteIds;
            if (usedIds == null) continue;

            int removed = usedIds.RemoveWhere(id => this.idleClassifier.IsIdleEmote(id));
            if (removed > 0) {
                changed = true;
                if (usedIds.Count == 0) {
                    idleOnlyModKeys ??= new List<string>();
                    idleOnlyModKeys.Add(kvp.Key);
                }
                else if (kvp.Value.PlayCount > stats.TotalEmotePlays) {
                    kvp.Value.PlayCount = stats.TotalEmotePlays;
                }
            }
        }

        if (idleOnlyModKeys != null)
            foreach (var modKey in idleOnlyModKeys) stats.Mods.Remove(modKey);

        if (changed) {
            int sumModPlays = stats.Mods.Values.Sum(m => m.PlayCount);
            stats.TotalModdedPlays = Math.Min(stats.TotalEmotePlays, sumModPlays);
            this.MarkDirty(this.utcNowProvider());
        }

        return changed;
    }

    private static CharacterStatistics EnsureNormalized(CharacterProfile profile) {
        if (profile.Statistics == null) profile.Statistics = new CharacterStatistics();
        if (profile.Statistics.Emotes == null) profile.Statistics.Emotes = new Dictionary<uint, EmoteStatEntry>();

        if (profile.Statistics.Mods == null)
            profile.Statistics.Mods = new Dictionary<string, ModStatEntry>(StringComparer.OrdinalIgnoreCase);
        else if (!ReferenceEquals(profile.Statistics.Mods.Comparer, StringComparer.OrdinalIgnoreCase))
            profile.Statistics.Mods = new Dictionary<string, ModStatEntry>(profile.Statistics.Mods, StringComparer.OrdinalIgnoreCase);

        return profile.Statistics;
    }

    public void Dispose() {
        if (this.isDisposed) return;
        this.isDisposed = true;

        this.framework.Update -= this.OnFrameworkUpdate;
        this.activeEmoteTracker.ActiveEmoteChanged -= this.OnActiveEmoteChanged;
        this.configService.ProfileLoaded -= this.OnProfileLoaded;
        this.emoteCache.CacheUpdated -= this.OnCacheUpdated;

        if (this.activeEmoteId != 0) {
            this.FinalizeCurrentActivation(this.utcNowProvider());
            this.isDirty = true;
        }

        if (this.isDirty) this.FlushSave();
    }
}