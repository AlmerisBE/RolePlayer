namespace RolePlayer.UI.MiniHud.Presenters;

using RolePlayer.Core.Configuration.Contracts;
using RolePlayer.Core.Configuration.Models;
using RolePlayer.UI.MainWindow.Contracts;
using RolePlayer.UI.MiniHud.Contracts;
using System;
using System.Collections.Generic;
using System.Linq;

public class MiniHudPresenter : IMiniHudPresenter, IMiniHudToggle {
    private IConfigurationService configService;
    private IMiniHudVisibilityService visibilityService;
    private List<IHudWidget> widgets;

    public IReadOnlyList<IHudWidget> Widgets => this.widgets;

    public MiniHudConfig Config {
        get {
            var pluginConfig = this.configService.GetConfig();
            if (pluginConfig.MiniHud == null) pluginConfig.MiniHud = new MiniHudConfig();
            if (pluginConfig.MiniHud.DisabledWidgetIds == null)
                pluginConfig.MiniHud.DisabledWidgetIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            return pluginConfig.MiniHud;
        }
    }

    public bool IsHudVisible => this.Config.IsVisible;

    public MiniHudPresenter(
        IConfigurationService configService,
        IMiniHudVisibilityService visibilityService,
        IEnumerable<IHudWidget> widgets) {

        this.configService = configService;
        this.visibilityService = visibilityService;
        this.widgets = widgets.OrderBy(w => w.SortOrder).ToList();
    }

    public void ToggleHud() => this.ToggleVisibility();

    public bool IsWidgetEnabled(string widgetId) => !this.Config.DisabledWidgetIds.Contains(widgetId);

    public void SetWidgetEnabled(string widgetId, bool enabled) {
        if (string.IsNullOrWhiteSpace(widgetId)) return;

        bool changed = enabled
            ? this.Config.DisabledWidgetIds.Remove(widgetId)
            : this.Config.DisabledWidgetIds.Add(widgetId);

        if (changed) this.configService.Save();
    }

    public bool ShouldRenderWidget(IHudWidget widget) {
        if (!this.IsWidgetEnabled(widget.WidgetId)) return false;

        var config = this.Config;
        if (!config.IsLocked) return true;

        if (config.HideWhenIdle || widget.AutoHideWhenIdle)
            return widget.HasActiveContent;

        return true;
    }

    public bool ShouldDisplayHud() {
        var config = this.Config;
        if (!config.IsVisible) return false;
        if (this.visibilityService.ShouldHide(config)) return false;

        foreach (var widget in this.widgets)
            if (this.ShouldRenderWidget(widget)) return true;

        return !config.IsLocked;
    }

    public void ToggleVisibility() => this.SetVisibility(!this.Config.IsVisible);

    public void SetVisibility(bool visible) {
        if (this.Config.IsVisible == visible) return;
        this.Config.IsVisible = visible;
        this.configService.Save();
    }

    public void ToggleLock() => this.SetLock(!this.Config.IsLocked);

    public void SetLock(bool locked) {
        if (this.Config.IsLocked == locked) return;
        this.Config.IsLocked = locked;
        this.configService.Save();
    }

    public void SetHideWhenIdle(bool hideWhenIdle) {
        if (this.Config.HideWhenIdle == hideWhenIdle) return;
        this.Config.HideWhenIdle = hideWhenIdle;
        this.configService.Save();
    }

    public void SetHideDeathRollWhenIdle(bool hideWhenIdle) {
        if (this.Config.HideDeathRollWhenIdle == hideWhenIdle) return;
        this.Config.HideDeathRollWhenIdle = hideWhenIdle;
        this.configService.Save();
    }

    public void SetHideInCombat(bool hideInCombat) {
        if (this.Config.HideInCombat == hideInCombat) return;
        this.Config.HideInCombat = hideInCombat;
        this.configService.Save();
    }

    public void SetHideInDuty(bool hideInDuty) {
        if (this.Config.HideInDuty == hideInDuty) return;
        this.Config.HideInDuty = hideInDuty;
        this.configService.Save();
    }

    public void SetScale(float scale) {
        float clamped = Math.Clamp(scale, 0.6f, 1.5f);
        if (Math.Abs(this.Config.Scale - clamped) < 0.001f) return;
        this.Config.Scale = clamped;
        this.configService.Save();
    }

    public void SetBackgroundAlpha(float alpha) {
        float clamped = Math.Clamp(alpha, 0.0f, 1.0f);
        if (Math.Abs(this.Config.BackgroundAlpha - clamped) < 0.001f) return;
        this.Config.BackgroundAlpha = clamped;
        this.configService.Save();
    }

    public void SetShowCommand(bool showCommand) {
        if (this.Config.ShowCommand == showCommand) return;
        this.Config.ShowCommand = showCommand;
        this.configService.Save();
    }

    public void SetShowModName(bool showModName) {
        if (this.Config.ShowModName == showModName) return;
        this.Config.ShowModName = showModName;
        this.configService.Save();
    }

    public void SetShowDuration(bool showDuration) {
        if (this.Config.ShowDuration == showDuration) return;
        this.Config.ShowDuration = showDuration;
        this.configService.Save();
    }

    public void SetDeathRollDefaultMax(int maxRoll) {
        int clamped = Math.Clamp(maxRoll, 2, 999);
        if (this.Config.DeathRollDefaultMax == clamped) return;
        this.Config.DeathRollDefaultMax = clamped;
        this.configService.Save();
    }

    public void SetDeathRollTimeoutMinutes(int minutes) {
        int clamped = Math.Clamp(minutes, 1, 60);
        if (this.Config.DeathRollTimeoutMinutes == clamped) return;
        this.Config.DeathRollTimeoutMinutes = clamped;
        this.configService.Save();
    }
}