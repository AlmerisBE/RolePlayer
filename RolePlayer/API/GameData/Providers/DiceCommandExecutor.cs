namespace RolePlayer.API.GameData.Providers;

using RolePlayer.API.Interop.Contracts;
using RolePlayer.Core.DeathRoll.Contracts;
using System;

public class DiceCommandExecutor : IDiceCommandExecutor {
    private INativeExecutionService nativeExecution;

    public DiceCommandExecutor(INativeExecutionService nativeExecution) {
        this.nativeExecution = nativeExecution;
    }

    public void ExecuteRandom(int maxRoll) {
        int clamped = Math.Clamp(maxRoll, 2, 999);
        this.nativeExecution.Execute($"/random {clamped}");
    }
}