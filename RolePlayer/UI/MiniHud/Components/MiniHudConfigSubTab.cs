namespace RolePlayer.UI.MiniHud.Components;

using Dalamud.Bindings.ImGui;
using RolePlayer.UI.Localization.Contracts;
using RolePlayer.UI.MainWindow.Contracts;
using RolePlayer.UI.MiniHud.Contracts;

public class MiniHudConfigSubTab : IConfigSubTab {
    private IMiniHudPresenter presenter;
    private ILocalizationService localization;

    public string TabName => this.localization.Translate("minihud_config_tab");
    public int SortOrder => 25;

    public MiniHudConfigSubTab(IMiniHudPresenter presenter, ILocalizationService localization) {
        this.presenter = presenter;
        this.localization = localization;
    }

    public void Draw() {
        var config = this.presenter.Config;

        ImGui.TextUnformatted(this.localization.Translate("minihud_config_title"));
        ImGui.Separator();
        ImGui.Spacing();

        bool isVisible = config.IsVisible;
        if (ImGui.Checkbox($"{this.localization.Translate("minihud_config_enable")}##mhVis", ref isVisible))
            this.presenter.SetVisibility(isVisible);

        bool isLocked = config.IsLocked;
        if (ImGui.Checkbox($"{this.localization.Translate("minihud_config_lock")}##mhLock", ref isLocked))
            this.presenter.SetLock(isLocked);

        bool hideIdle = config.HideWhenIdle;
        if (ImGui.Checkbox($"{this.localization.Translate("minihud_config_hide_idle")}##mhIdle", ref hideIdle))
            this.presenter.SetHideWhenIdle(hideIdle);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(this.localization.Translate("minihud_config_hide_idle_tooltip"));

        ImGui.Spacing();
        ImGui.TextDisabled(this.localization.Translate("config_hb_auto_hide"));

        bool hideCombat = config.HideInCombat;
        if (ImGui.Checkbox($"{this.localization.Translate("config_hb_combat")}##mhCombat", ref hideCombat))
            this.presenter.SetHideInCombat(hideCombat);

        ImGui.SameLine();

        bool hideDuty = config.HideInDuty;
        if (ImGui.Checkbox($"{this.localization.Translate("config_hb_duty")}##mhDuty", ref hideDuty))
            this.presenter.SetHideInDuty(hideDuty);

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        ImGui.TextDisabled(this.localization.Translate("minihud_config_appearance"));
        ImGui.Spacing();

        float scalePercent = config.Scale * 100f;
        ImGui.SetNextItemWidth(150f);
        if (ImGui.SliderFloat($"{this.localization.Translate("config_hb_scale")}##mhScale", ref scalePercent, 60f, 150f, "%.0f%%"))
            this.presenter.SetScale(scalePercent / 100f);

        float opacityPercent = config.BackgroundAlpha * 100f;
        ImGui.SetNextItemWidth(150f);
        if (ImGui.SliderFloat($"{this.localization.Translate("minihud_config_opacity")}##mhAlpha", ref opacityPercent, 0f, 100f, "%.0f%%"))
            this.presenter.SetBackgroundAlpha(opacityPercent / 100f);

        ImGui.Spacing();

        bool showCommand = config.ShowCommand;
        if (ImGui.Checkbox($"{this.localization.Translate("minihud_config_show_cmd")}##mhCmd", ref showCommand))
            this.presenter.SetShowCommand(showCommand);

        bool showMod = config.ShowModName;
        if (ImGui.Checkbox($"{this.localization.Translate("minihud_config_show_mod")}##mhMod", ref showMod))
            this.presenter.SetShowModName(showMod);

        bool showDuration = config.ShowDuration;
        if (ImGui.Checkbox($"{this.localization.Translate("minihud_config_show_duration")}##mhDur", ref showDuration))
            this.presenter.SetShowDuration(showDuration);

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        ImGui.TextDisabled(this.localization.Translate("minihud_config_dr_section"));
        ImGui.Spacing();

        bool hideDrIdle = config.HideDeathRollWhenIdle;
        if (ImGui.Checkbox($"{this.localization.Translate("minihud_config_dr_hide_idle")}##mhDrIdle", ref hideDrIdle))
            this.presenter.SetHideDeathRollWhenIdle(hideDrIdle);

        int defaultMax = config.DeathRollDefaultMax;
        ImGui.SetNextItemWidth(110f);
        if (ImGui.InputInt($"{this.localization.Translate("minihud_config_dr_max")}##mhDrMax", ref defaultMax))
            this.presenter.SetDeathRollDefaultMax(defaultMax);

        int timeoutMin = config.DeathRollTimeoutMinutes;
        ImGui.SetNextItemWidth(110f);
        if (ImGui.SliderInt($"{this.localization.Translate("minihud_config_dr_timeout")}##mhDrTimeout", ref timeoutMin, 1, 30))
            this.presenter.SetDeathRollTimeoutMinutes(timeoutMin);

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        ImGui.TextDisabled(this.localization.Translate("minihud_config_widgets"));
        ImGui.Spacing();

        foreach (var widget in this.presenter.Widgets) {
            bool enabled = this.presenter.IsWidgetEnabled(widget.WidgetId);
            if (ImGui.Checkbox($"{this.localization.Translate(widget.DisplayNameKey)}##mhW_{widget.WidgetId}", ref enabled))
                this.presenter.SetWidgetEnabled(widget.WidgetId, enabled);
        }

        ImGui.Spacing();
    }
}