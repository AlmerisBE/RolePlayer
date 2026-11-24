namespace RolePlayer.Core.GameEngine.Contracts;

public interface ISystemMessageTracker {
    void TrackMessage(string message);
    bool IsSystemMessage(string message);
}