namespace RolePlayer.UI.Common.Components;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using RolePlayer.UI.Common.Contracts;
using System;
using System.Collections.Generic;
using System.Numerics;

public class SidebarNavigationComponent : ISidebarNavigationComponent {
    private static readonly Vector4 DefaultBadgeColor = new(0.68f, 0.68f, 0.68f, 1.0f);
    private static readonly Vector4 ActiveAccentColor = new(0.95f, 0.78f, 0.25f, 1.0f);

    public string Draw(string id, IReadOnlyList<SidebarNavItem> items, string selectedId, float width = 165f) {
        string nextSelected = selectedId;

        if (ImGui.BeginChild(id, new Vector2(width, 0), true, ImGuiWindowFlags.None)) {
            float innerWidth = ImGui.GetContentRegionAvail().X;
            const float rowHeight = 30f;

            for (int i = 0; i < items.Count; i++) {
                var item = items[i];
                if (!item.Visible) continue;

                bool isSelected = string.Equals(selectedId, item.Id, StringComparison.Ordinal);

                ImGui.PushID($"SidebarNav_{id}_{item.Id}");

                float rowStartY = ImGui.GetCursorPosY();
                if (ImGui.Selectable($"##SidebarBtn_{item.Id}", isSelected, ImGuiSelectableFlags.AllowItemOverlap, new Vector2(0, rowHeight))) {
                    nextSelected = item.Id;
                }

                float textY = rowStartY + (rowHeight - ImGui.GetTextLineHeight()) * 0.5f;

                ImGui.SetCursorPos(new Vector2(ImGui.GetStyle().WindowPadding.X + 6f, textY));
                if (isSelected) ImGui.PushStyleColor(ImGuiCol.Text, ActiveAccentColor);
                ImGui.PushFont(UiBuilder.IconFont);
                ImGui.TextUnformatted(item.Icon.ToIconString());
                ImGui.PopFont();
                if (isSelected) ImGui.PopStyleColor();

                ImGui.SetCursorPos(new Vector2(ImGui.GetStyle().WindowPadding.X + 30f, textY));
                if (isSelected) ImGui.PushStyleColor(ImGuiCol.Text, ActiveAccentColor);
                ImGui.TextUnformatted(item.Label);
                if (isSelected) ImGui.PopStyleColor();

                if (!string.IsNullOrEmpty(item.BadgeText)) {
                    float badgeWidth = ImGui.CalcTextSize(item.BadgeText).X;
                    float badgeX = ImGui.GetStyle().WindowPadding.X + innerWidth - badgeWidth - 6f;
                    if (badgeX > ImGui.GetStyle().WindowPadding.X + 36f) {
                        ImGui.SetCursorPos(new Vector2(badgeX, textY));
                        ImGui.TextColored(item.BadgeColor ?? DefaultBadgeColor, item.BadgeText);
                    }
                }

                ImGui.SetCursorPosY(rowStartY + rowHeight + ImGui.GetStyle().ItemSpacing.Y);
                ImGui.PopID();
            }
        }
        ImGui.EndChild();

        return nextSelected;
    }
}
