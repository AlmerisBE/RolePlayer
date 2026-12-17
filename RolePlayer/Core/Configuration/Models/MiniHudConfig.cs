namespace RolePlayer.Core.Configuration.Models;

using System;
using System.Collections.Generic;

[Serializable]
public class MiniHudConfig {
    public bool IsVisible { get; set; } = true;
    public bool IsLocked { get; set; } = false;
    public bool HideWhenIdle { get; set; } = false;
    public bool HideDeathRollWhenIdle { get; set; } = true;
    public bool HideInCombat { get; set; } = true;
    public bool HideInDuty { get; set; } = false;

    public float Scale { get; set; } = 1.0f;
    public float BackgroundAlpha { get; set; } = 0.75f;

    public bool ShowCommand { get; set; } = true;
    public bool ShowModName { get; set; } = true;
    public bool ShowDuration { get; set; } = true;

    public int DeathRollDefaultMax { get; set; } = 999;
    public int DeathRollTimeoutMinutes { get; set; } = 5;

    public HashSet<string> DisabledWidgetIds { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}