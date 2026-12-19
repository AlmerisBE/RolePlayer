namespace RolePlayer.UI.MainWindow.Components;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using RolePlayer.Core.Configuration.Contracts;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.UI.Localization.Contracts;
using RolePlayer.UI.MainWindow.Contracts;
using System;
using System.Numerics;

public class StatusBarComponent : IDisposable {
    private static readonly string OpenEmoteWindowIcon = FontAwesomeIcon.UserFriends.ToIconString();
    private static readonly string HudVisibleButtonLabel = $"{FontAwesomeIcon.Eye.ToIconString()}##ToggleMiniHudBtn";
    private static readonly string HudHiddenButtonLabel = $"{FontAwesomeIcon.EyeSlash.ToIconString()}##ToggleMiniHudBtn";

    private IEmoteExecutionService executionService;
    private IEmoteCache emoteCache;
    private IContextManagementService contextService;
    private ILocalizationService localization;
    private IMiniHudToggle miniHudToggle;

    private int unlockedEmotesCount = 0;
    private int totalEmotesCount = 0;

    private int cachedUnlockedCount = -1;
    private int cachedTotalCount = -1;
    private string? cachedUnlockedTemplate;
    private string cachedStatsText = string.Empty;

    public int UnlockedEmotesCount => this.unlockedEmotesCount;
    public int TotalEmotesCount => this.totalEmotesCount;

    public StatusBarComponent(
        IEmoteExecutionService executionService,
        IEmoteCache emoteCache,
        IContextManagementService contextService,
        ILocalizationService localization,
        IMiniHudToggle miniHudToggle) {

        this.executionService = executionService;
        this.emoteCache = emoteCache;
        this.contextService = contextService;
        this.localization = localization;
        this.miniHudToggle = miniHudToggle;

        this.emoteCache.CacheUpdated += this.UpdateStats;
        this.UpdateStats();
    }

    private void UpdateStats() {
        if (!this.emoteCache.IsReady) return;

        var emotes = this.emoteCache.GetCachedEmotes();
        int total = emotes.Count;
        int unlocked = 0;

        for (int i = 0; i < total; i++) {
            if (emotes[i].IsUnlocked) unlocked++;
        }

        this.totalEmotesCount = total;
        this.unlockedEmotesCount = unlocked;
        this.cachedUnlockedCount = -1;
    }

    public void Draw() {
        var height = ImGui.GetFrameHeight();

        if (ImGui.BeginChild("StatusBar", new Vector2(0, height), false, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse)) {
            ImGui.PushFont(UiBuilder.IconFont);
            if (ImGui.Button(OpenEmoteWindowIcon)) this.executionService.OpenNativeEmoteWindow();
            ImGui.PopFont();

            if (ImGui.IsItemHovered()) ImGui.SetTooltip(this.localization.Translate("main_status_tooltip_emote"));

            ImGui.SameLine();

            bool hudVisible = this.miniHudToggle.IsHudVisible;
            string hudButtonLabel = hudVisible ? HudVisibleButtonLabel : HudHiddenButtonLabel;
            if (hudVisible) ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.3f, 0.9f, 0.4f, 1.0f));

            ImGui.PushFont(UiBuilder.IconFont);
            if (ImGui.Button(hudButtonLabel)) this.miniHudToggle.ToggleHud();
            ImGui.PopFont();

            if (hudVisible) ImGui.PopStyleColor();
            if (ImGui.IsItemHovered()) ImGui.SetTooltip(this.localization.Translate("minihud_status_tooltip"));

            ImGui.SameLine();

            var currentContext = this.contextService.GetCurrentContext();
            ImGui.SetNextItemWidth(150f);
            if (ImGui.BeginCombo("##QuickContextSwitch", currentContext.Name)) {
                foreach (var ctx in this.contextService.GetAllContexts()) {
                    if (ImGui.Selectable(ctx.Name, ctx.Id == currentContext.Id)) this.contextService.SwitchContext(ctx.Id);
                }
                ImGui.EndCombo();
            }

            if (ImGui.IsItemHovered()) ImGui.SetTooltip(this.localization.Translate("main_status_tooltip_context"));

            string statsText = this.GetFormattedStatsText();
            var textSize = ImGui.CalcTextSize(statsText).X + ImGui.GetStyle().WindowPadding.X;

            ImGui.SameLine(ImGui.GetWindowContentRegionMax().X - textSize);
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(statsText);
        }
        ImGui.EndChild();
    }

    private string GetFormattedStatsText() {
        string currentTemplate = this.localization.Translate("main_status_unlocked");
        bool isValid = this.cachedUnlockedCount == this.unlockedEmotesCount &&
                       this.cachedTotalCount == this.totalEmotesCount &&
                       string.Equals(this.cachedUnlockedTemplate, currentTemplate, StringComparison.Ordinal);

        if (!isValid) {
            this.cachedUnlockedCount = this.unlockedEmotesCount;
            this.cachedTotalCount = this.totalEmotesCount;
            this.cachedUnlockedTemplate = currentTemplate;
            this.cachedStatsText = this.localization.Translate("main_status_unlocked", this.unlockedEmotesCount, this.totalEmotesCount);
        }

        return this.cachedStatsText;
    }

    public void Dispose() {
        this.emoteCache.CacheUpdated -= this.UpdateStats;
    }
}