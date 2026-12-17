namespace RolePlayer.UI.MainWindow.Tabs;

using Dalamud.Bindings.ImGui;
using RolePlayer.UI.EmoteBrowser.Contracts;
using RolePlayer.UI.Localization.Contracts;
using RolePlayer.UI.MainWindow.Contracts;
using RolePlayer.UI.MainWindow.Tabs.SubTabs;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

public class ConfigurationTab : IEmoteBrowserTab, IDisposable {
    private ILocalizationService localization;

    public string TabName => this.localization.Translate("config_tab_config");
    public int SortOrder => 99;
    public bool IsSidePanelOpen => this.isHotbarTabActive && this.hotbarConfigSubTab.IsSidePanelOpen;
    public IReadOnlyList<IConfigSubTab> OrderedExtraSubTabs => this.extraSubTabs;

    private GeneralConfigSubTab generalConfigSubTab;
    private HotbarConfigSubTab hotbarConfigSubTab;
    private GroupsConfigSubTab groupsConfigSubTab;
    private TagsConfigSubTab tagsConfigSubTab;
    private ContextsConfigSubTab contextsConfigSubTab;
    private HotkeysConfigSubTab hotkeysSubTab;
    private List<IConfigSubTab> extraSubTabs;
    private string[] extraSubTabScrollIds;

    private bool isHotbarTabActive = false;

    public ConfigurationTab(
        GeneralConfigSubTab generalConfigSubTab,
        HotbarConfigSubTab hotbarConfigSubTab,
        GroupsConfigSubTab groupsConfigSubTab,
        TagsConfigSubTab tagsConfigSubTab,
        ContextsConfigSubTab contextsConfigSubTab,
        ILocalizationService localization,
        HotkeysConfigSubTab hotkeysSubTab,
        IEnumerable<IConfigSubTab> extraSubTabs) {

        this.generalConfigSubTab = generalConfigSubTab;
        this.hotbarConfigSubTab = hotbarConfigSubTab;
        this.groupsConfigSubTab = groupsConfigSubTab;
        this.tagsConfigSubTab = tagsConfigSubTab;
        this.contextsConfigSubTab = contextsConfigSubTab;
        this.localization = localization;
        this.hotkeysSubTab = hotkeysSubTab;

        this.extraSubTabs = extraSubTabs.OrderBy(t => t.SortOrder).ToList();
        this.extraSubTabScrollIds = new string[this.extraSubTabs.Count];
        for (int i = 0; i < this.extraSubTabs.Count; i++)
            this.extraSubTabScrollIds[i] = $"ConfigScroll_Extra_{i}";
    }

    private void ResetTabStates() => this.isHotbarTabActive = false;

    public void Draw() {
        if (!ImGui.BeginTabBar("ConfigurationTabBar")) return;

        if (ImGui.BeginTabItem(this.localization.Translate("config_tab_general"))) {
            this.ResetTabStates();
            if (BeginSubTabScrollArea("ConfigScroll_General")) this.generalConfigSubTab.Draw();
            ImGui.EndChild();
            ImGui.EndTabItem();
        }

        if (ImGui.BeginTabItem(this.localization.Translate("config_tab_contexts"))) {
            this.ResetTabStates();
            if (BeginSubTabScrollArea("ConfigScroll_Contexts")) this.contextsConfigSubTab.Draw();
            ImGui.EndChild();
            ImGui.EndTabItem();
        }

        if (ImGui.BeginTabItem(this.localization.Translate("config_tab_hotbars"))) {
            this.ResetTabStates();
            this.isHotbarTabActive = true;
            if (BeginSubTabScrollArea("ConfigScroll_Hotbars")) this.hotbarConfigSubTab.Draw();
            ImGui.EndChild();
            ImGui.EndTabItem();
        }

        if (ImGui.BeginTabItem(this.hotkeysSubTab.Name)) {
            this.ResetTabStates();
            if (BeginSubTabScrollArea("ConfigScroll_Hotkeys")) this.hotkeysSubTab.Draw();
            ImGui.EndChild();
            ImGui.EndTabItem();
        }

        if (ImGui.BeginTabItem(this.localization.Translate("config_tab_groups"))) {
            this.ResetTabStates();
            if (BeginSubTabScrollArea("ConfigScroll_Groups")) this.groupsConfigSubTab.Draw();
            ImGui.EndChild();
            ImGui.EndTabItem();
        }

        if (ImGui.BeginTabItem(this.localization.Translate("config_tab_tags"))) {
            this.ResetTabStates();
            if (BeginSubTabScrollArea("ConfigScroll_Tags")) this.tagsConfigSubTab.Draw();
            ImGui.EndChild();
            ImGui.EndTabItem();
        }

        for (int i = 0; i < this.extraSubTabs.Count; i++) {
            var subTab = this.extraSubTabs[i];
            if (!ImGui.BeginTabItem(subTab.TabName)) continue;

            this.ResetTabStates();
            if (BeginSubTabScrollArea(this.extraSubTabScrollIds[i])) subTab.Draw();
            ImGui.EndChild();
            ImGui.EndTabItem();
        }

        ImGui.EndTabBar();
    }

    private static bool BeginSubTabScrollArea(string childId) =>
        ImGui.BeginChild(childId, Vector2.Zero, false, ImGuiWindowFlags.None);

    public void DrawSidePanel() {
        if (this.isHotbarTabActive) this.hotbarConfigSubTab.DrawSidePanel();
    }

    public void Dispose() { }
}