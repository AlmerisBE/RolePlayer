namespace RolePlayer.UI.Common.Contracts;

using Dalamud.Interface;
using System.Collections.Generic;
using System.Numerics;

public sealed record SidebarNavItem(
    string Id,
    string Label,
    FontAwesomeIcon Icon,
    string? BadgeText = null,
    Vector4? BadgeColor = null,
    bool Visible = true);

public interface ISidebarNavigationComponent {
    string Draw(string id, IReadOnlyList<SidebarNavItem> items, string selectedId, float width = 165f);
}
