namespace RolePlayer.Core.DeathRoll.Contracts;

public interface IDiceCommandExecutor {
    void ExecuteRandom(int maxRoll);
}