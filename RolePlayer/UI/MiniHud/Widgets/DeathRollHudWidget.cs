namespace RolePlayer.UI.MiniHud.Widgets;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using RolePlayer.Core.Configuration.Contracts;
using RolePlayer.Core.DeathRoll.Contracts;
using RolePlayer.Core.DeathRoll.Models;
using RolePlayer.UI.Localization.Contracts;
using RolePlayer.UI.MiniHud.Contracts;
using System;
using System.Numerics;

public class DeathRollHudWidget : IHudWidget {
    private static readonly string DiceIcon = FontAwesomeIcon.Dice.ToIconString();
    private static readonly string SkullIcon = FontAwesomeIcon.Skull.ToIconString();
    private static readonly string RestartButtonLabel = $"{FontAwesomeIcon.Redo.ToIconString()}##HudDrRestart";
    private static readonly string ClearButtonLabel = $"{FontAwesomeIcon.Times.ToIconString()}##HudDrClear";

    private IDeathRollService deathRollService;
    private IConfigurationService configService;
    private ILocalizationService localization;

    private int cachedDefaultMax = -1;
    private string? cachedStartBtnTemplate;
    private string cachedStartBtnLabel = string.Empty;
    private string cachedNewAfterLossBtnLabel = string.Empty;
    private string cachedRestartTooltip = string.Empty;

    private DeathRollSnapshot? cachedSnapshot;
    private string? cachedRollBtnTemplate;
    private string cachedHeaderPrimaryText = string.Empty;
    private string cachedHeaderRangeText = string.Empty;
    private string cachedRollNextBtnLabel = string.Empty;
    private string cachedActiveTurnTooltip = string.Empty;

    public string WidgetId => "death_roll";
    public string DisplayNameKey => "minihud_widget_deathroll";
    public int SortOrder => 30;
    public bool HasActiveContent => this.deathRollService.CurrentState != null;
    public bool AutoHideWhenIdle => this.configService.GetConfig().MiniHud.HideDeathRollWhenIdle;

    public DeathRollHudWidget(
        IDeathRollService deathRollService,
        IConfigurationService configService,
        ILocalizationService localization) {

        this.deathRollService = deathRollService;
        this.configService = configService;
        this.localization = localization;
    }

    public void Draw(float scale) {
        int defaultMax = this.deathRollService.DefaultMaxRoll;
        this.EnsureDefaultMaxStringsCached(defaultMax);

        var snapshot = this.deathRollService.CurrentState;
        float badgeSize = MathF.Round(36f * scale);

        if (snapshot == null) {
            this.DrawIdleState(badgeSize, scale);
            return;
        }

        this.EnsureSnapshotStringsCached(snapshot);
        this.DrawBadge(snapshot, badgeSize);

        ImGui.SameLine();

        ImGui.BeginGroup();
        this.DrawHeaderLine(snapshot);
        this.DrawActionButtons(snapshot, scale);
        ImGui.EndGroup();
    }

    private void EnsureDefaultMaxStringsCached(int defaultMax) {
        string startTemplate = this.localization.Translate("minihud_dr_start_btn");
        bool isValid = this.cachedDefaultMax == defaultMax &&
                       string.Equals(this.cachedStartBtnTemplate, startTemplate, StringComparison.Ordinal);

        if (isValid) return;

        this.cachedDefaultMax = defaultMax;
        this.cachedStartBtnTemplate = startTemplate;
        this.cachedStartBtnLabel = $"{this.localization.Translate("minihud_dr_start_btn", defaultMax)}##HudDrStartBtn";
        this.cachedNewAfterLossBtnLabel = $"{this.localization.Translate("minihud_dr_new_btn", defaultMax)}##HudDrNewAfterLoss";
        this.cachedRestartTooltip = this.localization.Translate("minihud_dr_tooltip_restart", defaultMax);
    }

    private void EnsureSnapshotStringsCached(DeathRollSnapshot snapshot) {
        string rollTemplate = this.localization.Translate("minihud_dr_roll_btn");
        bool isValid = ReferenceEquals(this.cachedSnapshot, snapshot) &&
                       string.Equals(this.cachedRollBtnTemplate, rollTemplate, StringComparison.Ordinal);

        if (isValid) return;

        this.cachedSnapshot = snapshot;
        this.cachedRollBtnTemplate = rollTemplate;

        string rollerDisplay = this.ResolveRollerLabel(snapshot);
        this.cachedHeaderPrimaryText = snapshot.IsGameOver
            ? this.localization.Translate("minihud_dr_lost", rollerDisplay, snapshot.LastRoll)
            : $"{rollerDisplay}: {snapshot.LastRoll}";

        this.cachedHeaderRangeText = $"(1-{snapshot.CurrentMaxRoll}) #{snapshot.TurnCount}";
        this.cachedRollNextBtnLabel = $"{this.localization.Translate("minihud_dr_roll_btn", snapshot.NextRollLimit)}##HudDrRollNext";

        string turnTipKey = !snapshot.IsLastRollerLocalPlayer ? "minihud_dr_tooltip_your_turn" : "minihud_dr_tooltip_waiting";
        this.cachedActiveTurnTooltip = this.localization.Translate(turnTipKey, snapshot.NextRollLimit);
    }

    private void DrawIdleState(float badgeSize, float scale) {
        var cursorPos = ImGui.GetCursorScreenPos();
        var size = new Vector2(badgeSize, badgeSize);
        bool badgeClicked = ImGui.InvisibleButton("##HudDrIdleBadge", size);
        bool badgeHovered = ImGui.IsItemHovered();

        var drawList = ImGui.GetWindowDrawList();
        drawList.AddRectFilled(cursorPos, cursorPos + size, ImGui.GetColorU32(new Vector4(0.08f, 0.08f, 0.08f, 0.75f)), 4f);
        drawList.AddRect(cursorPos, cursorPos + size, ImGui.GetColorU32(new Vector4(0.45f, 0.42f, 0.35f, 0.7f)), 4f, ImDrawFlags.None, 1f);

        if (badgeHovered) drawList.AddRectFilled(cursorPos, cursorPos + size, ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.14f)), 4f);

        DrawCenteredIcon(drawList, cursorPos, size, DiceIcon, new Vector4(0.75f, 0.72f, 0.65f, 0.9f));

        if (badgeClicked) this.deathRollService.StartNewRoll();
        if (badgeHovered) ImGui.SetTooltip(this.cachedRestartTooltip);

        ImGui.SameLine();

        ImGui.BeginGroup();
        ImGui.TextDisabled(this.localization.Translate("minihud_dr_title"));

        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(6f * scale, 2f * scale));
        if (ImGui.Button(this.cachedStartBtnLabel)) this.deathRollService.StartNewRoll();
        ImGui.PopStyleVar();
        ImGui.EndGroup();
    }

    private void DrawBadge(DeathRollSnapshot snapshot, float badgeSize) {
        var cursorPos = ImGui.GetCursorScreenPos();
        var size = new Vector2(badgeSize, badgeSize);
        bool clicked = ImGui.InvisibleButton("##HudDrActiveBadge", size);
        bool hovered = ImGui.IsItemHovered();

        var drawList = ImGui.GetWindowDrawList();
        drawList.AddRectFilled(cursorPos, cursorPos + size, ImGui.GetColorU32(new Vector4(0.05f, 0.05f, 0.05f, 0.88f)), 4f);

        Vector4 accentColor = snapshot.IsGameOver
            ? new Vector4(0.92f, 0.28f, 0.28f, 0.95f)
            : (!snapshot.IsLastRollerLocalPlayer
                ? new Vector4(0.95f, 0.75f, 0.25f, 0.95f)
                : new Vector4(0.45f, 0.75f, 0.95f, 0.85f));

        drawList.AddRect(cursorPos, cursorPos + size, ImGui.GetColorU32(accentColor), 4f, ImDrawFlags.None, 1.5f);

        if (hovered) drawList.AddRectFilled(cursorPos, cursorPos + size, ImGui.GetColorU32(new Vector4(1f, 1f, 1f, 0.16f)), 4f);

        string iconText = snapshot.IsGameOver ? SkullIcon : DiceIcon;
        DrawCenteredIcon(drawList, cursorPos, size, iconText, accentColor);

        if (clicked) this.deathRollService.RollNext();
        if (hovered) ImGui.SetTooltip(snapshot.IsGameOver ? this.cachedRestartTooltip : this.cachedActiveTurnTooltip);
    }

    private void DrawHeaderLine(DeathRollSnapshot snapshot) {
        if (snapshot.IsGameOver) ImGui.TextColored(new Vector4(0.95f, 0.35f, 0.35f, 1.0f), this.cachedHeaderPrimaryText);
        else ImGui.TextUnformatted(this.cachedHeaderPrimaryText);

        ImGui.SameLine();
        ImGui.TextDisabled(this.cachedHeaderRangeText);
    }

    private void DrawActionButtons(DeathRollSnapshot snapshot, float scale) {
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(6f * scale, 2f * scale));

        if (snapshot.IsGameOver) {
            ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.22f, 0.55f, 0.28f, 0.95f));
            if (ImGui.Button(this.cachedNewAfterLossBtnLabel)) this.deathRollService.StartNewRoll();
            ImGui.PopStyleColor();

            if (ImGui.IsItemHovered()) ImGui.SetTooltip(this.cachedRestartTooltip);
        }
        else {
            bool isOpponentRoll = !snapshot.IsLastRollerLocalPlayer;
            if (isOpponentRoll) ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.72f, 0.50f, 0.12f, 0.95f));

            if (ImGui.Button(this.cachedRollNextBtnLabel)) this.deathRollService.RollNext();

            if (isOpponentRoll) ImGui.PopStyleColor();
            if (ImGui.IsItemHovered()) ImGui.SetTooltip(this.cachedActiveTurnTooltip);

            ImGui.SameLine();

            ImGui.PushFont(UiBuilder.IconFont);
            if (ImGui.Button(RestartButtonLabel)) this.deathRollService.StartNewRoll();
            ImGui.PopFont();

            if (ImGui.IsItemHovered()) ImGui.SetTooltip(this.cachedRestartTooltip);
        }

        ImGui.SameLine();

        ImGui.PushFont(UiBuilder.IconFont);
        if (ImGui.Button(ClearButtonLabel)) this.deathRollService.Reset();
        ImGui.PopFont();

        if (ImGui.IsItemHovered()) ImGui.SetTooltip(this.localization.Translate("minihud_dr_tooltip_clear"));

        ImGui.PopStyleVar();
    }

    private string ResolveRollerLabel(DeathRollSnapshot snapshot) {
        if (snapshot.IsLastRollerLocalPlayer) return this.localization.Translate("minihud_dr_you");
        if (string.IsNullOrWhiteSpace(snapshot.LastRollerName)) return this.localization.Translate("minihud_dr_unknown");

        return snapshot.LastRollerName;
    }

    private static void DrawCenteredIcon(ImDrawListPtr drawList, Vector2 topLeft, Vector2 boxSize, string iconText, Vector4 color) {
        ImGui.PushFont(UiBuilder.IconFont);
        Vector2 textSize = ImGui.CalcTextSize(iconText);
        ImGui.PopFont();

        var iconPos = new Vector2(
            topLeft.X + (boxSize.X - textSize.X) * 0.5f,
            topLeft.Y + (boxSize.Y - textSize.Y) * 0.5f);

        drawList.AddText(UiBuilder.IconFont, ImGui.GetFontSize(), new Vector2(iconPos.X + 1f, iconPos.Y + 1f), ImGui.GetColorU32(new Vector4(0f, 0f, 0f, 0.9f)), iconText);
        drawList.AddText(UiBuilder.IconFont, ImGui.GetFontSize(), iconPos, ImGui.GetColorU32(color), iconText);
    }
}