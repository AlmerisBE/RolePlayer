namespace RolePlayer.API.GameData.Providers;

using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;
using Microsoft.Extensions.DependencyInjection;
using RolePlayer.API.Penumbra.Contracts;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;

public class LuminaEmotePathProvider : IEmotePathProvider, IDisposable {
    private const int CustomizeCheckIntervalFrames = 60;
    private static readonly string[] TimelineSuffixes = { "", "_start", "_loop", "_end" };

    private IDataManager dataManager;
    private IObjectTable objectTable;
    private IFramework framework;
    private Func<IPlayerCharacter, (byte Race, byte Gender, byte Clan)?> customizeReader;

    private ConcurrentDictionary<uint, string[]> timelineBaseKeysCache = new();
    private ConcurrentDictionary<(uint EmoteId, int CharaCode), string[]> pathsCache = new();

    private nint lastPlayerAddress = nint.Zero;
    private int frameCounter = 0;
    private volatile int cachedCharaCode = 101;
    private volatile bool isPlayerValid = false;

    [ActivatorUtilitiesConstructor]
    public LuminaEmotePathProvider(IDataManager dataManager, IObjectTable objectTable, IFramework framework)
        : this(dataManager, objectTable, framework, ReadPlayerCustomize) { }

    public LuminaEmotePathProvider(
        IDataManager dataManager,
        IObjectTable objectTable,
        IFramework framework,
        Func<IPlayerCharacter, (byte Race, byte Gender, byte Clan)?> customizeReader) {

        this.dataManager = dataManager;
        this.objectTable = objectTable;
        this.framework = framework;
        this.customizeReader = customizeReader;

        this.framework.Update += this.OnFrameworkUpdate;
    }

    private void OnFrameworkUpdate(IFramework fw) {
        var player = this.objectTable.LocalPlayer;
        if (player == null) {
            if (this.isPlayerValid) this.pathsCache.Clear();
            this.isPlayerValid = false;
            this.lastPlayerAddress = nint.Zero;
            this.frameCounter = 0;
            return;
        }

        nint currentAddress = player.Address;
        bool requiresImmediateRefresh = !this.isPlayerValid || currentAddress != this.lastPlayerAddress;

        if (!requiresImmediateRefresh) {
            this.frameCounter++;
            if (this.frameCounter < CustomizeCheckIntervalFrames) return;
        }

        this.frameCounter = 0;
        this.lastPlayerAddress = currentAddress;
        this.isPlayerValid = true;

        var customize = this.customizeReader(player);
        if (!customize.HasValue) return;

        var (race, gender, clan) = customize.Value;
        int newCharaCode = ComputeCharaCode(race, gender, clan);
        if (newCharaCode == this.cachedCharaCode) return;

        this.cachedCharaCode = newCharaCode;
        this.pathsCache.Clear();
    }

    public IEnumerable<string> GetEmoteGamePaths(uint emoteId) {
        int effectiveCharaCode = this.isPlayerValid ? this.cachedCharaCode : 0;
        var cacheKey = (emoteId, effectiveCharaCode);

        if (this.pathsCache.TryGetValue(cacheKey, out var cachedPaths)) return cachedPaths;

        var baseKeys = this.GetTimelineBaseKeys(emoteId);
        if (baseKeys.Length == 0) return Array.Empty<string>();

        var builtPaths = BuildPaths(baseKeys, effectiveCharaCode);
        this.pathsCache[cacheKey] = builtPaths;
        return builtPaths;
    }

    private string[] GetTimelineBaseKeys(uint emoteId) {
        if (this.timelineBaseKeysCache.TryGetValue(emoteId, out var cachedKeys)) return cachedKeys;

        var emoteSheet = this.dataManager.GetExcelSheet<Emote>();
        if (emoteSheet == null) return Array.Empty<string>();

        var emoteRow = emoteSheet.GetRowOrDefault(emoteId);
        if (!emoteRow.HasValue) {
            this.timelineBaseKeysCache[emoteId] = Array.Empty<string>();
            return Array.Empty<string>();
        }

        var keys = new List<string>();
        foreach (var actionTimelineRef in emoteRow.Value.ActionTimeline) {
            if (!actionTimelineRef.IsValid) continue;

            var rawKey = actionTimelineRef.Value.Key.ToString();
            if (string.IsNullOrEmpty(rawKey)) continue;

            var baseKey = StripTimelineSuffix(rawKey);
            if (!keys.Contains(baseKey, StringComparer.OrdinalIgnoreCase)) keys.Add(baseKey);
        }

        var resolvedKeys = keys.Count == 0 ? Array.Empty<string>() : keys.ToArray();
        this.timelineBaseKeysCache[emoteId] = resolvedKeys;
        return resolvedKeys;
    }

    private static string[] BuildPaths(string[] baseKeys, int effectiveCharaCode) {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var baseKey in baseKeys) {
            foreach (var suffix in TimelineSuffixes) {
                var key = $"{baseKey}{suffix}";

                paths.Add($"chara/action/{key}.tmb");

                if (effectiveCharaCode > 0) {
                    var specificPapPath = $"chara/human/c{effectiveCharaCode:D4}/animation/a0001/bt_common/{key}.pap";
                    paths.Add(specificPapPath);
                    paths.Add($"Animation/Animation/{specificPapPath}");
                    paths.Add($"Animation/{specificPapPath}");
                }

                var fallbackPapPath = $"chara/human/c0101/animation/a0001/bt_common/{key}.pap";
                paths.Add(fallbackPapPath);
                paths.Add($"Animation/Animation/{fallbackPapPath}");
                paths.Add($"Animation/{fallbackPapPath}");
            }
        }

        return paths.ToArray();
    }

    private static string StripTimelineSuffix(string rawKey) {
        if (rawKey.EndsWith("_start", StringComparison.OrdinalIgnoreCase)) return rawKey.Substring(0, rawKey.Length - 6);
        if (rawKey.EndsWith("_loop", StringComparison.OrdinalIgnoreCase)) return rawKey.Substring(0, rawKey.Length - 5);
        if (rawKey.EndsWith("_end", StringComparison.OrdinalIgnoreCase)) return rawKey.Substring(0, rawKey.Length - 4);
        return rawKey;
    }

    private static (byte Race, byte Gender, byte Clan)? ReadPlayerCustomize(IPlayerCharacter player) {
        var customize = player.Customize;
        if (customize.Length < 5) return null;

        return (customize[0], customize[1], customize[4]);
    }

    private static int ComputeCharaCode(byte race, byte gender, byte clan) {
        int charaCode = race switch {
            1 => clan == 2 ? 200 : 100,
            2 => 300,
            3 => 600,
            4 => 400,
            5 => 500,
            6 => 700,
            7 => 1100,
            8 => 1200,
            _ => 100
        };

        return charaCode + (gender == 0 ? 1 : 4);
    }

    public void Dispose() {
        this.framework.Update -= this.OnFrameworkUpdate;
    }
}