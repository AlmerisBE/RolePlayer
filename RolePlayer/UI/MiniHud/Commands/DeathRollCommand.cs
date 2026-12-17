namespace RolePlayer.UI.MiniHud.Commands;

using RolePlayer.Core.DeathRoll.Contracts;
using RolePlayer.UI.Command.Contracts;
using System;

public class DeathRollCommand : ICommand {
    private IDeathRollService deathRollService;

    public string CommandTrigger => "dr";
    public string Description => "Rolls the next Death Roll limit or starts/resets a session. Usage: /rp dr [max|new|reset]";

    public DeathRollCommand(IDeathRollService deathRollService) {
        this.deathRollService = deathRollService;
    }

    public void Execute(string arguments) {
        string arg = arguments.Trim();

        if (string.IsNullOrEmpty(arg)) {
            this.deathRollService.RollNext();
            return;
        }

        if (arg.Equals("reset", StringComparison.OrdinalIgnoreCase) || arg.Equals("clear", StringComparison.OrdinalIgnoreCase)) {
            this.deathRollService.Reset();
            return;
        }

        if (arg.Equals("new", StringComparison.OrdinalIgnoreCase)) {
            this.deathRollService.StartNewRoll();
            return;
        }

        if (int.TryParse(arg, out int customMax))
            this.deathRollService.StartNewRoll(customMax);
    }
}