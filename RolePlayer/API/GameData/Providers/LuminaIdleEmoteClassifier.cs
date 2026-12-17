namespace RolePlayer.API.GameData.Providers;

using Dalamud.Game;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;
using Microsoft.Extensions.DependencyInjection;
using RolePlayer.Core.Emotes.Contracts;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

public readonly record struct EmoteIdleMetadata(
    bool HasTextCommand,
    string EnglishCommand,
    string LocalizedCommand,
    string Name,
    uint IconId,
    string PrimaryTimelineKey,
    IReadOnlyList<string> AllTimelineKeys);

public class LuminaIdleEmoteClassifier : IIdleEmoteClassifier {
    public delegate bool MetadataTryReader(uint emoteId, out EmoteIdleMetadata? metadata);

    private static readonly HashSet<uint> KnownIdleAndSitIds = new() {
        0,  // Default standing idle
        50, // Sit (chair / furniture)
        51, // Stand up from chair transition
        52, // Ground Sit
        53, // Stand up from ground transition
        90  // Change Pose (/changepose, /cpose)
    };

    private static readonly HashSet<string> IdleAndSitCommands = new(StringComparer.OrdinalIgnoreCase) {
        "/sit",
        "/groundsit",
        "/changepose",
        "/cpose"
    };

    private IDataManager? dataManager;
    private MetadataTryReader metadataReader;
    private ConcurrentDictionary<uint, bool> classificationCache = new();

    [ActivatorUtilitiesConstructor]
    public LuminaIdleEmoteClassifier(IDataManager dataManager) {
        this.dataManager = dataManager;
        this.metadataReader = this.TryReadFromLumina;
    }

    public LuminaIdleEmoteClassifier(MetadataTryReader metadataReader) {
        this.metadataReader = metadataReader;
    }

    public bool IsIdleEmote(uint emoteId) {
        if (KnownIdleAndSitIds.Contains(emoteId)) return true;
        if (this.classificationCache.TryGetValue(emoteId, out bool cached)) return cached;

        if (!this.metadataReader(emoteId, out var metadata)) return false;

        bool isIdle = metadata == null || ClassifyMetadata(metadata.Value);
        this.classificationCache[emoteId] = isIdle;
        return isIdle;
    }

    private static bool ClassifyMetadata(EmoteIdleMetadata metadata) {
        if (!string.IsNullOrWhiteSpace(metadata.EnglishCommand) && IdleAndSitCommands.Contains(metadata.EnglishCommand))
            return true;

        if (!string.IsNullOrWhiteSpace(metadata.LocalizedCommand) && IdleAndSitCommands.Contains(metadata.LocalizedCommand))
            return true;

        if (!string.IsNullOrWhiteSpace(metadata.PrimaryTimelineKey) && IsIdleOrSitTimelineKey(metadata.PrimaryTimelineKey))
            return true;

        if (!metadata.HasTextCommand) {
            if (string.IsNullOrWhiteSpace(metadata.Name) && metadata.IconId == 0)
                return true;

            for (int i = 0; i < metadata.AllTimelineKeys.Count; i++)
                if (IsIdleOrSitTimelineKey(metadata.AllTimelineKeys[i])) return true;
        }

        return false;
    }

    private static bool IsIdleOrSitTimelineKey(string timelineKey) {
        if (string.IsNullOrWhiteSpace(timelineKey)) return false;

        int slashIndex = timelineKey.LastIndexOf('/');
        ReadOnlySpan<char> leaf = slashIndex >= 0 ? timelineKey.AsSpan(slashIndex + 1) : timelineKey.AsSpan();

        return leaf.StartsWith("idle", StringComparison.OrdinalIgnoreCase) ||
               leaf.StartsWith("b_idle", StringComparison.OrdinalIgnoreCase) ||
               leaf.StartsWith("u_idle", StringComparison.OrdinalIgnoreCase) ||
               leaf.StartsWith("c_pose", StringComparison.OrdinalIgnoreCase) ||
               leaf.StartsWith("b_c_pose", StringComparison.OrdinalIgnoreCase) ||
               leaf.StartsWith("u_c_pose", StringComparison.OrdinalIgnoreCase) ||
               leaf.StartsWith("s_pose", StringComparison.OrdinalIgnoreCase) ||
               leaf.StartsWith("chair_s_pose", StringComparison.OrdinalIgnoreCase) ||
               leaf.StartsWith("j_pose", StringComparison.OrdinalIgnoreCase);
    }

    private bool TryReadFromLumina(uint emoteId, out EmoteIdleMetadata? metadata) {
        metadata = null;
        if (this.dataManager == null) return false;

        var emoteSheet = this.dataManager.GetExcelSheet<Emote>();
        if (emoteSheet == null) return false;

        var row = emoteSheet.GetRowOrDefault(emoteId);
        if (!row.HasValue) return true;

        string localizedCommand = string.Empty;
        string englishCommand = string.Empty;
        bool hasTextCommand = false;

        if (row.Value.TextCommand.RowId != 0 && row.Value.TextCommand.IsValid) {
            localizedCommand = row.Value.TextCommand.Value.Command.ToString().Trim();
            hasTextCommand = !string.IsNullOrWhiteSpace(localizedCommand);

            var enCommandSheet = this.dataManager.GetExcelSheet<TextCommand>(ClientLanguage.English);
            if (enCommandSheet != null) {
                var enRow = enCommandSheet.GetRowOrDefault(row.Value.TextCommand.RowId);
                if (enRow.HasValue) englishCommand = enRow.Value.Command.ToString().Trim();
            }
        }

        string primaryTimeline = string.Empty;
        var allTimelines = new List<string>(4);

        foreach (var timelineRef in row.Value.ActionTimeline) {
            if (timelineRef.RowId == 0 || !timelineRef.IsValid) continue;

            string key = timelineRef.Value.Key.ToString();
            if (string.IsNullOrWhiteSpace(key)) continue;

            if (string.IsNullOrEmpty(primaryTimeline)) primaryTimeline = key;
            allTimelines.Add(key);
        }

        metadata = new EmoteIdleMetadata(
            hasTextCommand,
            englishCommand,
            localizedCommand,
            row.Value.Name.ToString(),
            row.Value.Icon,
            primaryTimeline,
            allTimelines);

        return true;
    }
}