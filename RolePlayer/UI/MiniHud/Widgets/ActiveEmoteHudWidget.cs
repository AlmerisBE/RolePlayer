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

public class ActiveEmoteHudWidget : IHudWidget {
    private IActiveEmoteTracker tracker;
    private IConfigurationService configService;
    private IEmoteExecutionService executionService;
    private ITextureProvider textureProvider;
    private IClientState clientState;
    private ILocalizationService localization;
    private Func<DateTime> utcNowProvider;

    public bool AutoHideWhenIdle => false;
    private uint cachedEmoteIdForDuration = 0;
    private int lastFormattedSeconds = -1;
    private string cachedDurationText = string.Empty;

    public string WidgetId => "active_emote";
    public string DisplayNameKey => "minihud_widget_active_emote";
    public int SortOrder => 10;
    public bool HasActiveContent => this.tracker.CurrentEmote != null;

    [ActivatorUtilitiesConstructor]
    public ActiveEmoteHudWidget(
        IActiveEmoteTracker tracker,
        IConfigurationService configService,
        IEmoteExecutionService executionService,
        ITextureProvider textureProvider,
        IClientState clientState,
        ILocalizationService localization)
        : this(tracker, configService, executionService, textureProvider, clientState, localization, null) { }

    public ActiveEmoteHudWidget(
        IActiveEmoteTracker tracker,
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
        var snapshot = this.tracker.CurrentEmote;
        float iconSize = MathF.Round(36f * scale);

        if (snapshot == null) {
            this.DrawIdlePlaceholder(iconSize);
            return;
        }

        var hudConfig = this.configService.GetConfig().MiniHud;
        this.DrawActiveEmoteIcon(snapshot, iconSize);

        ImGui.SameLine();

        ImGui.BeginGroup();
        this.DrawTitleLine(snapshot, hudConfig.ShowDuration);
        this.DrawCommandAndActionsLine(snapshot, hudConfig.ShowCommand, scale);

        if (hudConfig.ShowModName && snapshot.IsModded && !string.IsNullOrEmpty(snapshot.ModName))
            ImGui.TextColored(new Vector4(0.45f, 0.90f, 0.55f, 0.95f), this.localization.Translate("minihud_mod_badge", snapshot.ModName));

        ImGui.EndGroup();
    }

    private void DrawIdlePlaceholder(float iconSize) {
        var cursorPos = ImGui.GetCursorScreenPos();
        var size = new Vector2(iconSize, iconSize);
        ImGui.Dummy(size);

        var drawList = ImGui.GetWindowDrawList();
        drawList.AddRectFilled(cursorPos, cursorPos + size, ImGui.GetColorU32(new Vector4(0.08f, 0.08f, 0.08f, 0.7f)), 4f);
        drawList.AddRect(cursorPos, cursorPos + size, ImGui.GetColorU32(new Vector4(0.35f, 0.35f, 0.35f, 0.6f)), 4f, ImDrawFlags.None, 1f);

        ImGui.SameLine();

        ImGui.BeginGroup();
        ImGui.TextDisabled(this.localization.Translate("minihud_active_emote_label"));
        ImGui.TextDisabled(this.localization.Translate("minihud_idle"));
        ImGui.EndGroup();
    }

    private void DrawActiveEmoteIcon(ActiveEmoteSnapshot snapshot, float iconSize) {
        var cursorPos = ImGui.GetCursorScreenPos();
        var size = new Vector2(iconSize, iconSize);
        var drawList = ImGui.GetWindowDrawList();

        bool clicked = false;
        bool hovered = false;

        if (snapshot.HasVariations) {
            clicked = ImGui.InvisibleButton("##HudActiveEmoteIcon", size);
            hovered = ImGui.IsItemHovered();
        }
        else {
            ImGui.Dummy(size);
            hovered = ImGui.IsItemHovered();
        }

        drawList.AddRectFilled(cursorPos, cursorPos + size, ImGui.GetColorU32(new Vector4(0f, 0f, 0f, 0.85f)), 4f);

        if (snapshot.IconId != 0) {
            try {
                var lookup = new GameIconLookup { IconId = snapshot.IconId, HiRes = false };
                var iconWrap = this.textureProvider.GetFromGameIcon(lookup).GetWrapOrDefault();
                if (iconWrap != null) drawList.AddImage(iconWrap.Handle, cursorPos, cursorPos + size);
            }
            catch { }
        }

        Vector4 borderColor = snapshot.IsModded
            ? new Vector4(0.25f, 0.85f, 0.35f, 0.9f)
            : new Vector4(0.75f, 0.68f, 0.50f, 0.85f);

        drawList.AddRect(cursorPos, cursorPos + size, ImGui.GetColorU32(borderColor), 4f, ImDrawFlags.None, 1.5f);

        if (hovered && snapshot.HasVariations)
            drawList.AddRectFilled(cursorPos, cursorPos + size, ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.18f)), 4f);

        if (snapshot.HasVariations) {
            ImGui.PushFont(UiBuilder.IconFont);
            string syncIcon = FontAwesomeIcon.Sync.ToIconString();
            Vector2 syncSize = ImGui.CalcTextSize(syncIcon);
            ImGui.PopFont();

            var syncPos = new Vector2(cursorPos.X + iconSize - syncSize.X - 2f, cursorPos.Y + iconSize - syncSize.Y - 2f);
            drawList.AddText(UiBuilder.IconFont, ImGui.GetFontSize(), new Vector2(syncPos.X + 1f, syncPos.Y + 1f), ImGui.GetColorU32(new Vector4(0f, 0f, 0f, 1f)), syncIcon);
            drawList.AddText(UiBuilder.IconFont, ImGui.GetFontSize(), syncPos, ImGui.GetColorU32(new Vector4(0.25f, 0.86f, 0.25f, 1f)), syncIcon);
        }

        if (clicked) this.executionService.CyclePose();

        if (hovered) {
            string tip = snapshot.HasVariations
                ? $"{snapshot.Name}\n{this.localization.Translate("minihud_tooltip_cpose")}"
                : snapshot.Name;
            ImGui.SetTooltip(tip);
        }
    }

    private void DrawTitleLine(ActiveEmoteSnapshot snapshot, bool showDuration) {
        if (snapshot.IsModded) ImGui.TextColored(new Vector4(0.30f, 0.92f, 0.42f, 1.0f), $"★ {snapshot.Name}");
        else ImGui.TextUnformatted(snapshot.Name);

        if (!showDuration) return;

        int elapsedSeconds = (int)Math.Max(0, (this.utcNowProvider() - snapshot.StartedAtUtc).TotalSeconds);
        if (snapshot.EmoteId != this.cachedEmoteIdForDuration || elapsedSeconds != this.lastFormattedSeconds) {
            this.cachedEmoteIdForDuration = snapshot.EmoteId;
            this.lastFormattedSeconds = elapsedSeconds;
            this.cachedDurationText = $"({elapsedSeconds / 60:00}:{elapsedSeconds % 60:00})";
        }

        ImGui.SameLine();
        ImGui.TextDisabled(this.cachedDurationText);
    }

    private void DrawCommandAndActionsLine(ActiveEmoteSnapshot snapshot, bool showCommand, float scale) {
        bool hasCommand = !string.IsNullOrWhiteSpace(snapshot.LocalizedCommand);
        bool drewAnyElement = false;

        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(4f * scale, 1f * scale));

        if (showCommand && hasCommand) {
            bool showEnglishAlias = this.clientState.ClientLanguage != ClientLanguage.English &&
                                    !string.IsNullOrEmpty(snapshot.EnglishCommand) &&
                                    !string.Equals(snapshot.EnglishCommand, snapshot.LocalizedCommand, StringComparison.OrdinalIgnoreCase);

            string cmdDisplay = showEnglishAlias
                ? $"{snapshot.LocalizedCommand} / {snapshot.EnglishCommand}"
                : snapshot.LocalizedCommand;

            ImGui.AlignTextToFramePadding();
            ImGui.TextDisabled(cmdDisplay);
            ImGui.SameLine();

            ImGui.PushFont(UiBuilder.IconFont);
            if (ImGui.Button($"{FontAwesomeIcon.Copy.ToIconString()}##HudCopyCmd"))
                ImGui.SetClipboardText(snapshot.LocalizedCommand);
            ImGui.PopFont();

            if (ImGui.IsItemHovered()) ImGui.SetTooltip(this.localization.Translate("browser_ctx_copy"));
            drewAnyElement = true;
        }

        if (snapshot.HasVariations) {
            if (drewAnyElement) ImGui.SameLine();

            ImGui.PushFont(UiBuilder.IconFont);
            if (ImGui.Button($"{FontAwesomeIcon.Sync.ToIconString()}##HudCyclePose"))
                this.executionService.CyclePose();
            ImGui.PopFont();

            if (ImGui.IsItemHovered()) ImGui.SetTooltip(this.localization.Translate("minihud_tooltip_cpose"));
            drewAnyElement = true;
        }

        ImGui.PopStyleVar();

        if (!drewAnyElement && !string.IsNullOrEmpty(snapshot.Category))
            ImGui.TextDisabled(snapshot.Category);
    }
}