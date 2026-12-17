namespace RolePlayer.UI.MiniHud.Contracts;

using RolePlayer.Core.Configuration.Models;
using System.Collections.Generic;

public interface IMiniHudPresenter {
    MiniHudConfig Config { get; }
    IReadOnlyList<IHudWidget> Widgets { get; }

    bool ShouldDisplayHud();
    bool ShouldRenderWidget(IHudWidget widget);
    bool IsWidgetEnabled(string widgetId);
    void SetWidgetEnabled(string widgetId, bool enabled);

    void ToggleVisibility();
    void SetVisibility(bool visible);
    void ToggleLock();
    void SetLock(bool locked);
    void SetHideWhenIdle(bool hideWhenIdle);
    void SetHideDeathRollWhenIdle(bool hideWhenIdle);
    void SetHideInCombat(bool hideInCombat);
    void SetHideInDuty(bool hideInDuty);
    void SetScale(float scale);
    void SetBackgroundAlpha(float alpha);
    void SetShowCommand(bool showCommand);
    void SetShowModName(bool showModName);
    void SetShowDuration(bool showDuration);
    void SetDeathRollDefaultMax(int maxRoll);
    void SetDeathRollTimeoutMinutes(int minutes);
}