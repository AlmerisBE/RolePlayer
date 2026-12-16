namespace RolePlayer.UI.MainWindow.Contracts;

public interface IConfigSubTab {
    string TabName { get; }
    int SortOrder { get; }
    void Draw();
}