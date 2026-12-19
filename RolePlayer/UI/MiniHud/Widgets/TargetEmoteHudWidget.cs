namespace RolePlayer.UI.MiniHud.Widgets;

using Dalamud.Bindings.ImGui;
using Dalamud.Game;
using Dalamud.Interface;
using Dalamud.Interface.Textures;
using Dalamud.Plugin.Services;
using Microsoft.Extensions.DependencyInjection;
using RolePlayer.Core.Configuration.Contracts;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.Core.Emotes.Models;
using RolePlayer.UI.Localization.Contracts;
using RolePlayer.UI.MiniHud.Contracts;
using System;
using System.Numerics;

public class TargetEmoteHudWidget : IHudWidget {
    private static readonly string CopyCommandButtonLabel = $"{FontAwesomeIcon.Copy.ToIconString()}##HudTargetCopyCmd";
    private static readonly string MimicButtonLabel = $"{FontAwesomeIcon.Play.ToIconString()}##HudTargetMimic";
    private static readonly string LockIcon = FontAwesomeIcon.Lock.ToIconString();

    private ITargetEmoteTracker tracker;
    private IConfigurationService configService;
    private IEmoteExecutionService executionService;
    private ITextureProvider textureProvider;
    private IClientState clientState;
    private ILocalizationService localization;
    private Func<DateTime> utcNowProvider;

    private ulong cachedTargetIdForDuration = 0;
    private uint cachedEmoteIdForDuration = 0;
    private int lastFormattedSeconds = -1;
    private string cachedDurationText = string.Empty;

    private string? cachedHeaderTargetName;
    private string? cachedHeaderTemplate;
    private string cachedTargetHeaderText = string.Empty;

    private TargetEmoteSnapshot? cachedSnapshot;
    private ClientLanguage cachedLanguage;
    private string? cachedMimicTemplate;
    private string? cachedLockedTemplate;
    private string cachedCommandDisplay = string.Empty;
    private string cachedMimicTooltip = string.Empty;
    private string cachedLockedTooltip = string.Empty;

    public bool AutoHideWhenIdle => false;
    public string WidgetId => "target_emote";
    public string DisplayNameKey => "minihud_widget_target_emote";
    public int SortOrder => 20;
    public bool HasActiveContent => this.tracker.CurrentTarget is { HasActiveEmote: true };

    [ActivatorUtilitiesConstructor]
    public TargetEmoteHudWidget(
        ITargetEmoteTracker tracker,
        IConfigurationService configService,
        IEmoteExecutionService executionService,
        ITextureProvider textureProvider,
        IClientState clientState,
        ILocalizationService localization)
        : this(tracker, configService, executionService, textureProvider, clientState, localization, null) { }

    public TargetEmoteHudWidget(
        ITargetEmoteTracker tracker,
        IConfigurationService configService,
        IEmoteExecutionService executionService,
        ITextureProvider textureProvider,
        IClientState clientState,
        ILocalizationService localization,
        Func<DateTime>? utcNowProvider) {

        this.tracker = tracker;
        this.configService = configService;
        this.executionService = executionService;
        this.textureProvider = textureProvider;
        this.clientState = clientState;
        this.localization = localization;
        this.utcNowProvider = utcNowProvider ?? (() => DateTime.UtcNow);
    }

    public void Draw(float scale) {
        var snapshot = this.tracker.CurrentTarget;
        float iconSize = MathF.Round(36f * scale);

        if (snapshot == null || !snapshot.HasActiveEmote) {
            this.DrawIdleOrNoTargetPlaceholder(snapshot, iconSize);
            return;
        }

        this.EnsureSnapshotStringsCached(snapshot);

        var hudConfig = this.configService.GetConfig().MiniHud;
        bool canMimic = snapshot.IsUnlockedForLocalPlayer && !string.IsNullOrWhiteSpace(snapshot.LocalizedCommand);

        this.DrawTargetEmoteIcon(snapshot, iconSize, canMimic);

        ImGui.SameLine();

        ImGui.BeginGroup();
        ImGui.TextColored(new Vector4(0.55f, 0.80f, 0.98f, 0.95f), this.GetTargetHeaderText(snapshot.TargetName));
        this.DrawEmoteNameAndDuration(snapshot, hudConfig.ShowDuration);
        this.DrawCommandAndActions(snapshot, hudConfig.ShowCommand, canMimic, scale);
        ImGui.EndGroup();
    }

    private string GetTargetHeaderText(string targetName) {
        string currentTemplate = this.localization.Translate("minihud_target_header");
        bool isValid = string.Equals(this.cachedHeaderTargetName, targetName, StringComparison.Ordinal) &&
                       string.Equals(this.cachedHeaderTemplate, currentTemplate, StringComparison.Ordinal);

        if (!isValid) {
            this.cachedHeaderTargetName = targetName;
            this.cachedHeaderTemplate = currentTemplate;
            this.cachedTargetHeaderText = this.localization.Translate("minihud_target_header", targetName);
        }

        return this.cachedTargetHeaderText;
    }

    private void EnsureSnapshotStringsCached(TargetEmoteSnapshot snapshot) {
        ClientLanguage currentLang = this.clientState.ClientLanguage;
        string mimicTemplate = this.localization.Translate("minihud_tooltip_mimic");
        string lockedTemplate = this.localization.Translate("browser_details_not_unlocked");

        bool isValid = ReferenceEquals(this.cachedSnapshot, snapshot) &&
                       this.cachedLanguage == currentLang &&
                       string.Equals(this.cachedMimicTemplate, mimicTemplate, StringComparison.Ordinal) &&
                       string.Equals(this.cachedLockedTemplate, lockedTemplate, StringComparison.Ordinal);

        if (isValid) return;

        this.cachedSnapshot = snapshot;
        this.cachedLanguage = currentLang;
        this.cachedMimicTemplate = mimicTemplate;
        this.cachedLockedTemplate = lockedTemplate;

        bool showEnglishAlias = currentLang != ClientLanguage.English &&
                                !string.IsNullOrEmpty(snapshot.EnglishCommand) &&
                                !string.Equals(snapshot.EnglishCommand, snapshot.LocalizedCommand, StringComparison.OrdinalIgnoreCase);

        this.cachedCommandDisplay = showEnglishAlias
            ? $"{snapshot.LocalizedCommand} / {snapshot.EnglishCommand}"
            : snapshot.LocalizedCommand;

        this.cachedMimicTooltip = $"{snapshot.EmoteName}\n{mimicTemplate}";
        this.cachedLockedTooltip = this.BuildLockedTooltip(snapshot, lockedTemplate);
    }

    private void DrawIdleOrNoTargetPlaceholder(TargetEmoteSnapshot? snapshot, float iconSize) {
        var cursorPos = ImGui.GetCursorScreenPos();
        var size = new Vector2(iconSize, iconSize);
        ImGui.Dummy(size);

        var drawList = ImGui.GetWindowDrawList();
        drawList.AddRectFilled(cursorPos, cursorPos + size, ImGui.GetColorU32(new Vector4(0.08f, 0.08f, 0.08f, 0.7f)), 4f);
        drawList.AddRect(cursorPos, cursorPos + size, ImGui.GetColorU32(new Vector4(0.30f, 0.45f, 0.58f, 0.6f)), 4f, ImDrawFlags.None, 1f);

        ImGui.SameLine();

        ImGui.BeginGroup();
        if (snapshot == null || string.IsNullOrEmpty(snapshot.TargetName)) {
            ImGui.TextDisabled(this.localization.Translate("minihud_target_emote_label"));
            ImGui.TextDisabled(this.localization.Translate("minihud_no_target"));
        }
        else {
            ImGui.TextColored(new Vector4(0.55f, 0.80f, 0.98f, 0.85f), this.GetTargetHeaderText(snapshot.TargetName));
            ImGui.TextDisabled(this.localization.Translate("minihud_idle"));
        }
        ImGui.EndGroup();
    }

    private void DrawTargetEmoteIcon(TargetEmoteSnapshot snapshot, float iconSize, bool canMimic) {
        var cursorPos = ImGui.GetCursorScreenPos();
        var size = new Vector2(iconSize, iconSize);
        var drawList = ImGui.GetWindowDrawList();

        bool clicked = canMimic && ImGui.InvisibleButton("##HudTargetEmoteIcon", size);
        if (!canMimic) ImGui.Dummy(size);
        bool hovered = ImGui.IsItemHovered();

        drawList.AddRectFilled(cursorPos, cursorPos + size, ImGui.GetColorU32(new Vector4(0f, 0f, 0f, 0.85f)), 4f);

        if (snapshot.IconId != 0) {
            try {
                var lookup = new GameIconLookup { IconId = snapshot.IconId, HiRes = false };
                var iconWrap = this.textureProvider.GetFromGameIcon(lookup).GetWrapOrDefault();
                if (iconWrap != null) drawList.AddImage(iconWrap.Handle, cursorPos, cursorPos + size);
            }
            catch { }
        }

        drawList.AddRect(cursorPos, cursorPos + size, ImGui.GetColorU32(new Vector4(0.35f, 0.72f, 0.95f, 0.90f)), 4f, ImDrawFlags.None, 1.5f);

        if (hovered && canMimic) drawList.AddRectFilled(cursorPos, cursorPos + size, ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.18f)), 4f);

        if (clicked) this.executionService.ExecuteEmote(snapshot.EmoteId);
        if (hovered) ImGui.SetTooltip(canMimic ? this.cachedMimicTooltip : this.cachedLockedTooltip);
    }

    private void DrawEmoteNameAndDuration(TargetEmoteSnapshot snapshot, bool showDuration) {
        ImGui.TextUnformatted(snapshot.EmoteName);

        if (!showDuration || snapshot.StartedAtUtc == DateTime.MinValue) return;

        int elapsedSeconds = (int)Math.Max(0, (this.utcNowProvider() - snapshot.StartedAtUtc).TotalSeconds);
        if (snapshot.TargetObjectId != this.cachedTargetIdForDuration ||
            snapshot.EmoteId != this.cachedEmoteIdForDuration ||
            elapsedSeconds != this.lastFormattedSeconds) {

            this.cachedTargetIdForDuration = snapshot.TargetObjectId;
            this.cachedEmoteIdForDuration = snapshot.EmoteId;
            this.lastFormattedSeconds = elapsedSeconds;
            this.cachedDurationText = $"({elapsedSeconds / 60:00}:{elapsedSeconds % 60:00})";
        }

        ImGui.SameLine();
        ImGui.TextDisabled(this.cachedDurationText);
    }

    private void DrawCommandAndActions(TargetEmoteSnapshot snapshot, bool showCommand, bool canMimic, float scale) {
        bool hasCommand = !string.IsNullOrWhiteSpace(snapshot.LocalizedCommand);
        bool drewAnyElement = false;

        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(4f * scale, 1f * scale));

        if (showCommand && hasCommand) {
            ImGui.AlignTextToFramePadding();
            ImGui.TextDisabled(this.cachedCommandDisplay);
            ImGui.SameLine();

            ImGui.PushFont(UiBuilder.IconFont);
            if (ImGui.Button(CopyCommandButtonLabel)) ImGui.SetClipboardText(snapshot.LocalizedCommand);
            ImGui.PopFont();

            if (ImGui.IsItemHovered()) ImGui.SetTooltip(this.localization.Translate("browser_ctx_copy"));
            drewAnyElement = true;
        }

        if (canMimic) {
            if (drewAnyElement) ImGui.SameLine();

            ImGui.PushFont(UiBuilder.IconFont);
            if (ImGui.Button(MimicButtonLabel)) this.executionService.ExecuteEmote(snapshot.EmoteId);
            ImGui.PopFont();

            if (ImGui.IsItemHovered()) ImGui.SetTooltip(this.localization.Translate("minihud_tooltip_mimic"));
            drewAnyElement = true;
        }
        else if (snapshot.IsUnlockable && !snapshot.IsUnlockedForLocalPlayer) {
            if (drewAnyElement) ImGui.SameLine();

            ImGui.AlignTextToFramePadding();
            ImGui.PushFont(UiBuilder.IconFont);
            ImGui.TextDisabled(LockIcon);
            ImGui.PopFont();

            if (ImGui.IsItemHovered()) ImGui.SetTooltip(this.cachedLockedTooltip);
            drewAnyElement = true;
        }

        ImGui.PopStyleVar();

        if (!drewAnyElement && !string.IsNullOrEmpty(snapshot.Category)) ImGui.TextDisabled(snapshot.Category);
    }

    private string BuildLockedTooltip(TargetEmoteSnapshot snapshot, string lockedLine) {
        if (!snapshot.IsUnlockable || snapshot.IsUnlockedForLocalPlayer) return snapshot.EmoteName;
        if (string.IsNullOrWhiteSpace(snapshot.UnlockRequirement)) return $"{snapshot.EmoteName}\n{lockedLine}";

        return $"{snapshot.EmoteName}\n{lockedLine}\n{this.localization.Translate("browser_details_unlock_source", snapshot.UnlockRequirement)}";
    }
}