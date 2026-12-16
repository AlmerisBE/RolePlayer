namespace RolePlayer.UI.MiniHud.Contracts;

public interface IHudWidget {
    string WidgetId { get; }
    string DisplayNameKey { get; }
    int SortOrder { get; }
    bool HasActiveContent { get; }
    void Draw(float scale);
}