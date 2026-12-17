namespace RolePlayer.Core.GameEngine.Contracts;

public interface IGamePersistentStateService {
    bool TryGetValue(string key, out string value);
    long GetLongOrDefault(string key, long defaultValue);
    void SetValue(string key, string value);
}