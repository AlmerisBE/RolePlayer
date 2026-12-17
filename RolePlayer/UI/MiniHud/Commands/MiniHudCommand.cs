namespace RolePlayer.UI.MiniHud.Commands;

using RolePlayer.UI.Command.Contracts;
using RolePlayer.UI.MiniHud.Contracts;
using System;

public class MiniHudCommand : ICommand {
    private IMiniHudPresenter presenter;

    public string CommandTrigger => "hud";
    public string Description => "Toggles the RolePlayer Mini-HUD overlay. Usage: /rp hud [lock|idle]";

    public MiniHudCommand(IMiniHudPresenter presenter) {
        this.presenter = presenter;
    }

    public void Execute(string arguments) {
        string arg = arguments.Trim();

        if (string.IsNullOrEmpty(arg)) {
            this.presenter.ToggleVisibility();
            return;
        }

        if (arg.Equals("lock", StringComparison.OrdinalIgnoreCase)) {
            this.presenter.ToggleLock();
            return;
        }

        if (arg.Equals("idle", StringComparison.OrdinalIgnoreCase))
            this.presenter.SetHideWhenIdle(!this.presenter.Config.HideWhenIdle);
    }
}