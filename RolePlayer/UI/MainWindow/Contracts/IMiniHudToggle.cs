namespace RolePlayer.UI.MainWindow.Contracts;

public interface IMiniHudToggle {
    bool IsHudVisible { get; }
    void ToggleHud();
}