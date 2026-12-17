namespace RolePlayer.UI.MiniHud.Contracts;

public interface IHudWidget {
    string WidgetId { get; }
    string DisplayNameKey { get; }
    int SortOrder { get; }
    bool HasActiveContent { get; }
    bool AutoHideWhenIdle { get; }
    void Draw(float scale);
}